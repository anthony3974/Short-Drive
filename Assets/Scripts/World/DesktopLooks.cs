#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShortDrive
{
    /// <summary>
    /// Playing in the editor shows the PC's graphics (sharp shadows, full resolution), even while the editor is set to
    /// build for Android, which would otherwise use the phone's. A PC build uses them anyway, and the phone has its own
    /// settings, without shadows.
    /// </summary>
    static class DesktopLooks
    {
        const string PcPipeline = "Assets/Settings/PC_RPAsset.asset";

        static RenderPipelineAsset before;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Use()
        {
            // The device simulator counts as a phone.
            if (Application.isMobilePlatform) return;
            before = QualitySettings.renderPipeline;
            QualitySettings.renderPipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PcPipeline);
            Application.quitting += Restore;
        }

        // The setting belongs to the project, so it goes back when play stops.
        static void Restore()
        {
            Application.quitting -= Restore;
            QualitySettings.renderPipeline = before;
        }
    }
}
#endif
