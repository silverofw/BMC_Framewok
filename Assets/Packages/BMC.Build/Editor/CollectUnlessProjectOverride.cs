using System.IO;
using YooAsset.Editor;

namespace BMC.Build.Editor
{
    /// <summary>
    /// YooAsset 收集規則：專案資料夾裡已經有同名檔，就不收這一份。
    ///
    /// 用在套件 Samples（例如 BMC.UIToolkit 的內建面板）：UITMgr 用 "UIT_" + 面板類別名當位址，
    /// 專案想換掉某個內建面板的版面，只要在專案的 UIT 資料夾放一份同名的 uxml，套件那份就不收，
    /// 位址不撞名，C# 不用動。直接改 Samples 的檔案不行，更新套件會被蓋回去。
    ///
    /// 比對的專案資料夾：收集器的 UserData 有填就用它，沒填用 <see cref="DefaultProjectFolder"/>。
    /// 資料夾不存在就全部照收。
    /// </summary>
    [DisplayName("收集所有資源（專案 UIT 有同名檔就跳過）")]
    public class CollectUnlessProjectOverride : IAssetFilterRule
    {
        /// <summary>沒填 UserData 時比對的資料夾。</summary>
        public static string DefaultProjectFolder = "Assets/yoo/DefaultPackage/UIT";

        public string FindAssetType => EAssetFilterType.All.ToString();

        public bool IsCollectAsset(AssetFilterRuleData data)
        {
            string folder = string.IsNullOrWhiteSpace(data.UserData) ? DefaultProjectFolder : data.UserData.Trim();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                return true;
            string fileName = Path.GetFileName(data.AssetPath);
            return Directory.GetFiles(folder, fileName, SearchOption.AllDirectories).Length == 0;
        }
    }
}
