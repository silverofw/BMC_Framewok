-- 面板外框框圖產生器：配色 × 外形 × 寬度，逐張輸出（規格見 wiki plan_ui_metrics〈外框與框槽〉）。
--
--   "D:\SteamLibrary\steamapps\common\Aseprite\Aseprite.exe" -b --script gen_frame_set.lua
--
-- 產出：ArtProject~/Aseprite/UI/FrameSet/Frame_<配色>_<外形>_w<寬>[_dark].aseprite／.png（_dark＝深色模式，先跑 gen_dark_theme.py）
--       Assets/yoo/DefaultPackage/Sprite/UI/FrameSet/Frame_<配色>_<外形>_w<寬>.png
--
-- 【尺寸】9x9＝框槽 4 顆×2＋中段 1 顆；Sprite Border 4、PPU 16，USS -unity-slice-* 一律 4。
-- 【框槽】外框只畫在離外緣 4 顆以內；沒畫到的地方透明，內容位置不跟著寬度或外形變。
-- 【加外形】在 shapes 加一個名字、在 paint() 加一段畫法；【加配色】在 palettes 加一列六色。
local function required(name)
  local value = app.params[name]
  assert(value and value ~= "", "Missing --script-param " .. name)
  return value
end
local outDir = required("source-dir") .. "/"
local projDir = required("sprites-dir") .. "/"
local SLOT = 4
local N = SLOT * 2 + 1

-- 六色：line 外線、fill 框內底、light 凸面亮、dark 凸面暗、shadow 影子、corner 實線角飾
-- 版面一律是 dotown（深字），所以每款 fill 都是淺底、line 是深色
local palettes = dofile(required("light-palettes"))
local shapes = { "solid", "shadow", "raised", "inset" }
-- 深色模式：每款配色一組深色六色，由 gen_dark_theme.py 換算產生；檔名加 _dark
local darkPalettes = dofile(required("dark-palettes"))
local themes = { { suffix="", list=palettes }, { suffix="_dark", list=darkPalettes } }

local function rgba(hex)
  return app.pixelColor.rgba(math.floor(hex / 65536) % 256, math.floor(hex / 256) % 256, hex % 256, 255)
end
local CLEAR = app.pixelColor.rgba(0, 0, 0, 0)

-- 回傳這一格的顏色（hex）或 nil＝透明
local function paint(shape, w, p, x, y)
  local dl, dt, dr, db = x, y, N - 1 - x, N - 1 - y
  local d = math.min(dl, dt, dr, db)
  if shape == "solid" then
    -- 等寬線；寬 2 顆以上四角放 w×w 角飾
    if d < w then
      if w > 1 and math.min(dl, dr) < w and math.min(dt, db) < w then return p.corner end
      return p.line
    end
    return p.fill
  elseif shape == "shadow" then
    -- 方框靠左上、影子往右下錯開 w-1 顆；框線 1 顆
    local s = w - 1
    if dr >= s and db >= s then
      if dl == 0 or dt == 0 or dr == s or db == s then return p.line end
      return p.fill
    elseif dl >= s and dt >= s then
      return p.shadow
    end
    return nil
  elseif w == 1 and (shape == "raised" or shape == "inset") then
    -- Orthogonal default: one source-pixel edge; legacy widths 2–4 stay available.
    local yEdge = shape == "raised" and (N - 1) or 0
    if y == yEdge then return shape == "raised" and p.dark or p.shadow end
    return p.fill
  else
    -- 凸／凹：最外 1 顆線，往內 w-1 顆斜面；左上一面、右下一面，右上與左下的對角歸左上那面
    if d == 0 then return p.line end
    if d < w then
      local topLeft = (dl == d or dt == d)
      if dt == d and dr == d then topLeft = true end
      if dl == d and db == d then topLeft = true end
      local hi = topLeft
      if shape == "inset" then hi = not topLeft end
      return hi and p.light or p.dark
    end
    return p.fill
  end
end

-- MsgPanel prototype: orthogonal faces, one source pixel of depth, no bevel/corner decoration.
-- --script-param msg-only=1 exports only these four transparent 9-slice edges.
local function exportMsgEdges()
  for _, theme in ipairs(themes) do
    local p = theme.list[1]
    for _, edge in ipairs({ "raised", "inset" }) do
      local spr = Sprite(N, N, ColorMode.RGB)
      local img = spr.cels[1].image
      img:clear(CLEAR)
      local y = edge == "raised" and (N - 1) or 0
      for x = 0, N - 1 do img:drawPixel(x, y, rgba(edge == "raised" and p.dark or p.shadow)) end
      local name = "Frame_Msg_" .. edge .. theme.suffix
      spr:saveAs(outDir .. name .. ".aseprite")
      spr:saveCopyAs(outDir .. name .. ".png")
      spr:saveCopyAs(projDir .. name .. ".png")
      spr:close()
    end
  end
end
app.fs.makeAllDirectories(outDir)
app.fs.makeAllDirectories(projDir)
if app.params["orthogonal-only"] ~= "1" then exportMsgEdges() end
if app.params["msg-only"] == "1" then
  print("done MsgPanel edges 4")
  return
end

app.fs.makeAllDirectories(outDir)
app.fs.makeAllDirectories(projDir)
local count = 0
for _, theme in ipairs(themes) do
for _, p in ipairs(theme.list) do
  for _, shape in ipairs(shapes) do
    for w = 1, SLOT do
      if app.params["orthogonal-only"] ~= "1" or (w == 1 and (shape == "raised" or shape == "inset")) then
      local spr = Sprite(N, N, ColorMode.RGB)
      local img = spr.cels[1].image
      for y = 0, N - 1 do
        for x = 0, N - 1 do
          local c = paint(shape, w, p, x, y)
          img:drawPixel(x, y, c and rgba(c) or CLEAR)
        end
      end
      local name = string.format("Frame_%s_%s_w%d%s", p.id, shape, w, theme.suffix)
      spr:saveAs(outDir .. name .. ".aseprite")
      spr:saveCopyAs(outDir .. name .. ".png")
      spr:saveCopyAs(projDir .. name .. ".png")
      spr:close()
      count = count + 1
      end
    end
  end
end
end
print("done " .. count)
