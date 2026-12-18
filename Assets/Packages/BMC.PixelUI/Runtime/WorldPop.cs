using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>以 UI Toolkit 顯示跟隨世界座標的飄字。</summary>
    public sealed class WorldPop
    {
        private readonly Func<VisualElement, Vector3, Vector2> panelPoint;

        public WorldPop(Func<VisualElement, Vector3, Vector2> panelPoint)
        {
            this.panelPoint = panelPoint ?? throw new ArgumentNullException(nameof(panelPoint));
        }

        /// <summary>傷害數字停多久（毫秒），跟舊版 DamageText 的 1.5 秒一樣。</summary>
        const long DamageMs = 1500;

        /// <summary>表情泡泡停多久（毫秒），跟舊版 EmojiPanel 的 1 秒一樣。</summary>
        const long EmojiMs = 1000;

        /// <summary>升級飄字停多久（毫秒）。比傷害數字久一點，一行可能列好幾項（wx-t512）。</summary>
        const long LevelUpMs = 2000;

        /// <summary>
        /// 傷害數字。顏色跟著「誰打的」：我方（TEAM_A）水藍、其他朱紅 —— 跟舊版用 ColorStyle.TEAM_A／B 同一個意思。
        /// </summary>
        public void Damage(VisualElement layer, Vector3 world, long damage, bool byTeamA)
        {
            if (layer?.panel == null)
                return;
            var label = new Label(damage.ToString()) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("bmc-pop");
            label.AddToClassList(byTeamA ? "bmc-pop--team-a" : "bmc-pop--team-b");
            Place(layer, label, world);
            layer.Add(label);
            // 下一幀才加 --up，transition 才會從初始值播起（跟 Toast、升級提示同一個理由）
            label.schedule.Execute(() => label.AddToClassList("bmc-pop--up")).ExecuteLater(16);
            label.schedule.Execute(label.RemoveFromHierarchy).ExecuteLater(DamageMs);
        }

        /// <summary>表情泡泡：跟著 <paramref name="follow"/> 回傳的世界座標走；回傳 null（角色不見了）就提早收掉。</summary>
        public void Emoji(VisualElement layer, Func<Vector3?> follow, string text)
        {
            if (layer?.panel == null || follow == null)
                return;
            var start = follow();
            if (start == null)
                return;
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("bmc-pop");
            label.AddToClassList("bmc-pop--emoji");
            Place(layer, label, start.Value);
            layer.Add(label);
            var tick = label.schedule.Execute(() =>
            {
                var at = follow();
                if (at == null)
                    label.RemoveFromHierarchy();
                else
                    Place(layer, label, at.Value);
            }).Every(16);
            label.schedule.Execute(() =>
            {
                tick.Pause();
                label.RemoveFromHierarchy();
            }).ExecuteLater(EmojiMs);
        }

        /// <summary>
        /// 升級飄字（wx-t512）：「HP +3　火 +1」從角色頭上往上飄、淡出。
        /// 跟著角色走（升級常在走動、打鬥中途），往上飄交給 USS 的 translate，位置每一幀重設。
        /// </summary>
        public void LevelUp(VisualElement layer, Func<Vector3?> follow, string text)
        {
            if (layer?.panel == null || follow == null || string.IsNullOrEmpty(text))
                return;
            var start = follow();
            if (start == null)
                return;
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("bmc-pop");
            label.AddToClassList("bmc-pop--level");
            Place(layer, label, start.Value);
            layer.Add(label);
            label.schedule.Execute(() => label.AddToClassList("bmc-pop--up")).ExecuteLater(16);
            var tick = label.schedule.Execute(() =>
            {
                var at = follow();
                if (at != null)
                    Place(layer, label, at.Value);
            }).Every(16);
            label.schedule.Execute(() =>
            {
                tick.Pause();
                label.RemoveFromHierarchy();
            }).ExecuteLater(LevelUpMs);
        }

        private void Place(VisualElement layer, VisualElement e, Vector3 world)
        {
            var p = panelPoint(layer, world);
            e.style.left = p.x;
            e.style.top = p.y;
        }
    }
}
