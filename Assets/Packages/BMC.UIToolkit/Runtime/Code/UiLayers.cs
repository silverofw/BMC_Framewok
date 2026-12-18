namespace BMC.UIToolkit
{
    /// <summary>
    /// 面板層級別名 —— 一律用這裡的名字，不要直接寫 UILayer 的值。
    /// 全部用 SCENE_*：換場景時 UITMgr 一併關掉。全域層留給 MsgPanel／Toast／LoadPanel／Debug。
    /// </summary>
    public static class UiLayers
    {
        public const UILayer Hud = UILayer.SCENE_UI_0;
        public const UILayer StoryMask = UILayer.SCENE_UI_1;
        public const UILayer World = UILayer.SCENE_UI_2;
        public const UILayer Menu = UILayer.SCENE_UI_3;
        public const UILayer Popup = UILayer.SCENE_UI_4;
        public const UILayer Cutscene = UILayer.SCENE_UI_TOP;
    }
}
