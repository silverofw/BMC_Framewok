"""面板外框的 USS 組合規則產生器（wx-t609，wiki plan_ui_metrics〈外框與框槽〉）。

執行：python gen_frame_uss.py --uss STYLE.uss --palettes PALETTE [PALETTE ...]

把 UIT_Game.uss 裡 FrameSet 標記之間的區塊整段重寫（沒有就加在檔尾）。框圖由 gen_frame_set.lua 產，
兩支的配色、外形、寬度清單要一致。

- 根節點掛 bmc-fpal--配色、bmc-fshape--外形、bmc-fw--寬度（FrameSkin.StampRoot），底下的 .bmc-frame 照組合挑圖。
  配色只換外框顏色；版面一律是 bmc-skin--dotown（UIT_Dotown.uss）。
- 外框設定的預覽塊掛 bmc-preview--配色、bmc-pshape--外形、bmc-pw--寬度（FrameSkin.Preview）。
- 選擇器有四個（預覽三個）class，權重高過各面板對 .bmc-frame 的舊規則（多為兩、三個 class），
  所以外框一律由框圖畫：border-width 0、底色透明、九宮格切 4。
- 深色模式（根節點多掛 .bmc-theme--dark；預覽塊掛 .bmc-ptheme--dark）多一個 class，蓋過亮色那條，改用 *_dark 框圖。
- --uitk-tex 只給 /ui 網頁預覽（1 顆＝2 點），Unity 不認這個變數；有些舊規則把它設成 1px，這裡蓋回來。
"""
import argparse
from pathlib import Path

SHAPES = ["solid", "shadow", "raised", "inset"]
WIDTHS = [1, 2, 3, 4]
SLOT = 4
BEGIN = "/* ==== FrameSet 外框組合規則：gen_frame_uss.py 產生，勿手改 ==== */"
END = "/* ==== FrameSet 結束 ==== */"
BODY = (f"background-image: url(\"../Sprite/UI/FrameSet/Frame_{{p}}_{{s}}_w{{w}}{{d}}.png\"); background-color: rgba(0, 0, 0, 0); "
        f"border-width: 0; -unity-slice-left: {SLOT}; -unity-slice-top: {SLOT}; -unity-slice-right: {SLOT}; "
        f"-unity-slice-bottom: {SLOT}; -unity-slice-scale: 1px; --uitk-tex: 2px;")


def block(palettes, sprite_dir):
    lines = [BEGIN]
    for theme, ptheme, d in (("", "", ""), (".bmc-theme--dark", ".bmc-ptheme--dark", "_dark")):
        for p in palettes:
            for s in SHAPES:
                for w in WIDTHS:
                    body = BODY.format(p=p, s=s, w=w, d=d).replace("../Sprite/UI/FrameSet", sprite_dir, 1)
                    lines.append(f"{theme}.bmc-fpal--{p}.bmc-fshape--{s}.bmc-fw--{w} .bmc-frame {{ {body} }}")
                    lines.append(f"{ptheme}.bmc-preview--{p}.bmc-pshape--{s}.bmc-pw--{w} {{ {body} }}")
    lines.append(END)
    return lines


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--uss", type=Path, required=True)
    parser.add_argument("--palettes", nargs="+", required=True)
    parser.add_argument("--sprite-dir", default="../Sprite/UI/FrameSet")
    args = parser.parse_args()
    raw = args.uss.read_bytes()
    bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig")
    nl = "\r\n" if "\r\n" in text else "\n"
    gen = nl.join(block(args.palettes, args.sprite_dir))
    if BEGIN in text:
        a = text.index(BEGIN)
        b = text.index(END) + len(END)
        text = text[:a] + gen + text[b:]
    else:
        if not text.endswith(nl):
            text += nl
        text += nl + gen + nl
    out = text.encode("utf-8")
    args.uss.write_bytes((b"\xef\xbb\xbf" if bom else b"") + out)
    print(f"{args.uss}: {2 * len(args.palettes) * len(SHAPES) * len(WIDTHS)} 組（亮、暗 × 外框＋預覽各一條）")


if __name__ == "__main__":
    main()
