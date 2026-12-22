#if UNITY_6000_7_OR_NEWER
using System;
using System.Collections.Generic;
using System.IO;
using Unity.ProjectAuditor.Editor;
using Unity.ProjectAuditor.Editor.Core;
using Unity.ProjectAuditor.Editor.AssetAnalysis;
using UnityEditor;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// BMC0001：影片開了轉檔（Transcode）。
    ///
    /// 【為什麼】大量過場影片一旦開轉檔，每次重新匯入或換平台都要整批重轉，
    /// 打包時間暴增，而且轉出來的檔通常比原檔更大。影片應該在進專案前就轉好規格，
    /// 匯入時保持原樣。內建規則沒有檢查這一項。
    /// </summary>
    internal sealed class BmcVideoTranscodeAnalyzer : AssetsModuleAnalyzer
    {
        internal const string BMC0001 = nameof(BMC0001);

        static readonly Descriptor k_Descriptor = new Descriptor(
            BMC0001,
            "Video: Transcoding enabled",
            Areas.BuildTime | Areas.BuildSize,
            "The <b>Transcode</b> option is enabled in the Video Clip import settings. Every reimport or platform switch re-encodes the clip, which slows builds and often produces a larger file than the source.",
            "Encode videos to the target format before importing them and disable <b>Transcode</b> in the import settings (default and platform overrides).")
        {
            MessageFormat = "Video '{0}' has transcoding enabled ({1})",
            Fixer = (issue, analysisParams) =>
            {
                var importer = AssetImporter.GetAtPath(issue.RelativePath) as VideoClipImporter;
                if (importer == null) return false;
                var settings = importer.defaultTargetSettings;
                settings.enableTranscoding = false;
                importer.defaultTargetSettings = settings;
                foreach (var target in k_Targets)
                {
                    var t = importer.GetTargetSettings(target);
                    if (t == null || !t.enableTranscoding) continue;
                    t.enableTranscoding = false;
                    importer.SetTargetSettings(target, t);
                }
                importer.SaveAndReimport();
                return true;
            }
        };

        static readonly string[] k_Extensions = { ".mp4", ".mov", ".webm", ".m4v", ".avi", ".mpg", ".mpeg", ".ogv", ".wmv", ".asf", ".dv", ".vp8" };
        static readonly string[] k_Targets = { "Standalone", "Android", "iOS", "WebGL" };

        public override void Initialize(Action<Descriptor> registerDescriptor)
        {
            registerDescriptor(k_Descriptor);
        }

        public override IEnumerable<ReportItem> Analyze(AssetAnalysisContext context)
        {
            if (!context.IsDescriptorEnabled(k_Descriptor)) yield break;

            string ext = Path.GetExtension(context.AssetPath);
            if (string.IsNullOrEmpty(ext) || Array.IndexOf(k_Extensions, ext.ToLowerInvariant()) < 0) yield break;

            var importer = AssetImporter.GetAtPath(context.AssetPath) as VideoClipImporter;
            if (importer == null) yield break;

            string where = null;
            if (importer.defaultTargetSettings.enableTranscoding) where = "Default";
            else
            {
                foreach (var target in k_Targets)
                {
                    var t = importer.GetTargetSettings(target);
                    if (t != null && t.enableTranscoding) { where = target; break; }
                }
            }
            if (where == null) yield break;

            yield return context.CreateIssue(IssueCategory.AssetIssue, k_Descriptor.Id,
                    Path.GetFileName(context.AssetPath), where)
                .WithLocation(new Location(context.AssetPath));
        }
    }

    /// <summary>
    /// BMC0002：大張貼圖沒有壓縮。
    ///
    /// 【為什麼】一張 4096×4096 的未壓縮 RGBA 貼圖就佔 64 MB 記憶體與同量的包體，
    /// 而且常常只是匯入時忘了改設定。小圖（UI 圖示等）未壓縮是可以接受的取捨，
    /// 所以只看邊長超過門檻的圖。
    /// </summary>
    internal sealed class BmcUncompressedTextureAnalyzer : TextureModuleAnalyzer
    {
        internal const string BMC0002 = nameof(BMC0002);

        static readonly Descriptor k_Descriptor = new Descriptor(
            BMC0002,
            "Texture: Large texture is uncompressed",
            Areas.Memory | Areas.BuildSize,
            "A large texture is imported without compression. Uncompressed textures use several times more memory and build size than compressed ones.",
            "Set <b>Compression</b> to Normal or High Quality, or pick a compressed format in the platform override.")
        {
            MessageFormat = "Texture '{0}' ({1}) is uncompressed",
        };

#pragma warning disable CS0649
        [DiagnosticParameter("BmcUncompressedTextureSizeLimit", "Largest uncompressed texture size (pixels)",
            "Textures whose width * height is larger than this value squared raise an issue when they are uncompressed.", 1024)]
        int m_SizeLimit;
#pragma warning restore CS0649

        public override void Initialize(Action<Descriptor> registerDescriptor)
        {
            registerDescriptor(k_Descriptor);
        }

        public override IEnumerable<ReportItem> Analyze(TextureAnalysisContext context)
        {
            if (!context.IsDescriptorEnabled(k_Descriptor)) yield break;
            var importer = context.Importer;
            var texture = context.Texture;
            if (importer == null || texture == null) yield break;

            float limit = Mathf.Max(1, m_SizeLimit);
            if ((float)texture.width * texture.height <= limit * limit) yield break;

            bool uncompressed;
            var platform = context.ImporterPlatformSettings;
            if (platform != null && platform.overridden)
                uncompressed = IsUncompressedFormat(platform.format);
            else
                uncompressed = importer.textureCompression == TextureImporterCompression.Uncompressed;
            if (!uncompressed) yield break;

            yield return context.CreateIssue(IssueCategory.AssetIssue, k_Descriptor.Id,
                    context.Name, $"{texture.width}x{texture.height}")
                .WithLocation(new Location(importer.assetPath));
        }

        static bool IsUncompressedFormat(TextureImporterFormat format)
        {
            switch (format)
            {
                case TextureImporterFormat.RGBA32:
                case TextureImporterFormat.ARGB32:
                case TextureImporterFormat.RGB24:
                case TextureImporterFormat.RGBA16:
                case TextureImporterFormat.ARGB16:
                case TextureImporterFormat.RGB16:
                case TextureImporterFormat.RGBAHalf:
                case TextureImporterFormat.RGBAFloat:
                case TextureImporterFormat.RGB48:
                case TextureImporterFormat.RGBA64:
                    return true;
                default:
                    return false;
            }
        }
    }
}
#endif
