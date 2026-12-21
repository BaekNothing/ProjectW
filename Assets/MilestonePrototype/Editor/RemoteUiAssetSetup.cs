using System;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace ProjectW.MilestonePrototype.Editor
{
    public static class RemoteUiAssetSetup
    {
        private const string GroupName = "ProjectW Remote UI";
        private const string AssetRoot = "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI";

        [MenuItem("ProjectW/Hot Update/Setup Patchable StudioUI")]
        public static void Setup()
        {
            AddressableAssetSettings settings =
                UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) throw new InvalidOperationException("Addressables settings are missing.");

            AddressableAssetGroup group = settings.FindGroup(GroupName);
            if (group == null)
            {
                group = settings.CreateGroup(GroupName, false, false, false, null,
                    typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            }

            BundledAssetGroupSchema bundled = group.GetSchema<BundledAssetGroupSchema>();
            bundled.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteBuildPath);
            bundled.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteLoadPath);
            bundled.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;
            bundled.Compression = BundledAssetGroupSchema.BundleCompressionMode.LZ4;
            ContentUpdateGroupSchema contentUpdate = group.GetSchema<ContentUpdateGroupSchema>();
            contentUpdate.StaticContent = false;

            foreach (string guid in AssetDatabase.FindAssets(string.Empty, new[] { AssetRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetDatabase.IsValidFolder(path)) continue;
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension != ".uxml" && extension != ".uss" && extension != ".png") continue;

                AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group, false, false);
                string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                entry.address = extension == ".uxml" && name == "projectwroot"
                    ? PatchableUiCatalog.RootAddress
                    : "ui/studio/" + name;
            }

            EditorUtility.SetDirty(bundled);
            EditorUtility.SetDirty(contentUpdate);
            EditorUtility.SetDirty(group);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log("Registered the patchable StudioUI shell and styles in Remote Addressables.");
        }

        public static void SetupFromCommandLine() => Setup();
    }
}
