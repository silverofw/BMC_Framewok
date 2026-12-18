// 夜色換色打光的共用算式（wx-t675 圓形光、wx-t679 換色打光；wiki design/daynight〈燈火〉、plan_lighting C）。
//
// 兩個地方用：
//   - Sprite-NightLit.shader（tile、建築等單張圖）：#include 這個檔，frag 呼叫 NightShade。
//   - Sprite Skin Shader Graph（換裝角色）：檔案型 Custom Function「NightShade」，在 ApplySubmerge 之後、BaseColor 之前。
// 全域參數由 SceneLight.UploadShader 每幀寫；_NightSelf／_NightSelfColor 由 AgentView 對神氣纏身的角色用 MaterialPropertyBlock 逐個寫。
//
// 算式：
//   1. 亮度（A）：每盞燈 (1－距離/半徑)^Pow 相加（交疊自然融合），光色照亮度加權平均。距離先吸到美術像素格中心。
//   2. 量化（C）：亮度切成 Steps 階，每階上緣 Edge 寬度內用 4×4 Bayer 抖點過渡。
//   3. 暗處（B）：不乘藍紫色，改「換色」——色相往夜色微偏、亮度壓到 Lum、再照亮度混一層藍；
//      夕色、換色途中照 _NightMix 在「乘環境色」與「換色」之間取。
//   4. 照到的地方：原色乘一點光色（Warm），跟暗處照量化後的亮度內插。
// 角色乘色近似（SceneLight.LightAt／NightRecolor）跟這裡同一套，參數改了兩邊一起看。
#ifndef BMC_NIGHT_LIGHT_INCLUDED
#define BMC_NIGHT_LIGHT_INCLUDED

#define NIGHT_MAX_LIGHTS 32

float _NightOn;
float4 _NightAmbient;                // rgb 環境乘色（夕色、換色途中用）
float _NightMix;                     // 0＝只乘環境色，1＝完全換成夜色（B）
float4 _NightParams;                 // x 半徑（格）、y Pow、z YScale、w Steps
float4 _NightTone;                   // x 暗處亮度 Lum、y 混藍比例、z 色相偏移比例、w 夜色色相（0～1）
float4 _NightBlue;                   // rgb 混藍的色調（乘在亮度上）
float4 _NightMisc;                   // x 抖點寬 Edge、y 光色暖度 Warm、z 一格幾個美術像素
float _NightLightCount;
float4 _NightLightPos[NIGHT_MAX_LIGHTS];   // xy 光源腳下（世界）、z 閃爍扣掉的亮度（0～1）
float4 _NightLightCol[NIGHT_MAX_LIGHTS];   // rgb 光色（原色）
float _NightSelf;                    // 神氣纏身：身體往自己光色靠多少（0＝不靠；逐個 renderer 用 MaterialPropertyBlock 設）
float4 _NightSelfColor;              // 神氣纏身：自照的乘色（NightLight.Target(光色)）

float3 Night_RgbToHsl(float3 c)
{
    float mx = max(c.r, max(c.g, c.b));
    float mn = min(c.r, min(c.g, c.b));
    float l = (mx + mn) * 0.5;
    if (mx - mn < 1e-5)
        return float3(0, 0, l);
    float d = mx - mn;
    float s = l > 0.5 ? d / (2.0 - mx - mn) : d / (mx + mn);
    float h;
    if (mx == c.r) h = (c.g - c.b) / d + (c.g < c.b ? 6.0 : 0.0);
    else if (mx == c.g) h = (c.b - c.r) / d + 2.0;
    else h = (c.r - c.g) / d + 4.0;
    return float3(h / 6.0, s, l);
}

float Night_HueToRgb(float p, float q, float t)
{
    t = frac(t);
    if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
    if (t < 0.5) return q;
    if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
    return p;
}

float3 Night_HslToRgb(float3 hsl)
{
    if (hsl.y < 1e-5)
        return hsl.zzz;
    float q = hsl.z < 0.5 ? hsl.z * (1.0 + hsl.y) : hsl.z + hsl.y - hsl.z * hsl.y;
    float p = 2.0 * hsl.z - q;
    return float3(Night_HueToRgb(p, q, hsl.x + 1.0 / 3.0), Night_HueToRgb(p, q, hsl.x), Night_HueToRgb(p, q, hsl.x - 1.0 / 3.0));
}

// B：原色 → 夜色（不乘色）
float3 NightRecolor(float3 c)
{
    float3 hsl = Night_RgbToHsl(c);
    float dh = frac(_NightTone.w - hsl.x + 1.5) - 0.5;
    hsl.x = frac(hsl.x + dh * _NightTone.z + 1.0);
    if (hsl.y < 0.08) { hsl.x = _NightTone.w; hsl.y = 0.18; }   // 灰白的東西夜裡帶一點藍
    hsl.z *= _NightTone.x;
    float3 n = Night_HslToRgb(hsl);
    float y = dot(n, float3(0.299, 0.587, 0.114));
    return lerp(n, min(1.0, y * _NightBlue.rgb), _NightTone.y);
}

float Night_Bayer4(int2 ip)
{
    // 4×4 Bayer：0 8 2 10 / 12 4 14 6 / 3 11 1 9 / 15 7 13 5
    int i = ((ip.y & 3) << 2) | (ip.x & 3);
    float v = 0;
    if (i == 0) v = 0; else if (i == 1) v = 8; else if (i == 2) v = 2; else if (i == 3) v = 10;
    else if (i == 4) v = 12; else if (i == 5) v = 4; else if (i == 6) v = 14; else if (i == 7) v = 6;
    else if (i == 8) v = 3; else if (i == 9) v = 11; else if (i == 10) v = 1; else if (i == 11) v = 9;
    else if (i == 12) v = 15; else if (i == 13) v = 7; else if (i == 14) v = 13; else v = 5;
    return (v + 0.5) / 16.0;
}

// 世界座標 p（xy）上的原色 c 夜裡長怎樣；_NightOn 關著時呼叫端自己跳過
float3 NightShade(float3 c, float2 p)
{
    float radius = _NightParams.x;
    float pw = _NightParams.y;
    float ys = _NightParams.z;
    float steps = _NightParams.w;
    float px = _NightMisc.z;

    // 1. 亮度相加、光色加權平均
    float sum = 0;
    float3 lc = 0;
    int n = (int)_NightLightCount;
    for (int i = 0; i < NIGHT_MAX_LIGHTS; i++)
    {
        if (i >= n)
            break;
        // 光源腳下落在美術像素格線上，相對位移吸到像素中心＝整格像素同一個亮度
        float2 q = (floor((p - _NightLightPos[i].xy) * px) + 0.5) / px;
        float d = sqrt(q.x * q.x + q.y * q.y * ys * ys);
        float f = pow(max(0.0, 1.0 - d / radius), pw);
        f = max(0.0, f - _NightLightPos[i].z);
        sum += f;
        lc += _NightLightCol[i].rgb * f;
    }

    // 2. 量化成 steps 階，每階上緣 edge 寬度內抖點
    float t = min(1.0, sum) * steps;
    float lo = floor(t);
    float fr = t - lo;
    float b = Night_Bayer4((int2)floor(p * px));
    float edge = _NightMisc.x;
    float up = (fr > 1.0 - edge && b < (fr - (1.0 - edge)) / edge) ? 1.0 : 0.0;
    float lv = min(steps, lo + up) / steps;

    // 3. 暗處：乘環境色 ↔ 換色
    float3 dark = lerp(c * _NightAmbient.rgb, NightRecolor(c), _NightMix);
    if (sum <= 0.0)
        return dark;

    // 4. 照到的地方：原色乘一點光色
    float3 col = lc / sum;
    float3 lit = c * lerp(float3(1, 1, 1), col * 1.15, _NightMisc.y);
    return lerp(dark, lit, lv);
}

// Shader Graph 檔案型 Custom Function（Sprite Skin）：節點精度固定 Single，只用 _float；_half 給預覽或日後改精度時備用
void NightShade_float(float3 InRGB, float3 PositionWS, out float3 OutRGB)
{
    OutRGB = InRGB;
    if (_NightOn > 0.5)
    {
        float3 s = NightShade(InRGB, PositionWS.xy);
        if (_NightSelf > 0.0)
            s = lerp(s, InRGB * _NightSelfColor.rgb, _NightSelf);
        OutRGB = s;
    }
}

void NightShade_half(half3 InRGB, half3 PositionWS, out half3 OutRGB)
{
    float3 o;
    NightShade_float((float3)InRGB, (float3)PositionWS, o);
    OutRGB = (half3)o;
}

#endif
