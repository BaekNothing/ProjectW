using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace ProjectW.MilestonePrototype.Editor
{
    public static class RemotePortraitAssetSetup
    {
        private const string GroupName = "ProjectW Remote Portraits";
        private const string AssetRoot =
            "Assets/MilestonePrototype/RemoteAssets/Portraits/Crew/OfficeV1";
        private const string AddressRoot = "portraits/crew/office/v1/";

        [MenuItem("ProjectW/Hot Update/Setup Office Crew Portraits")]
        public static void Setup()
        {
            AddressableAssetSettings settings =
                UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) throw new InvalidOperationException("Addressables settings are missing.");
            AddressableAssetGroup group = settings.FindGroup(GroupName);
            if (group == null) throw new InvalidOperationException($"Addressables group '{GroupName}' is missing.");

            foreach (AddressableAssetEntry entry in
                     new List<AddressableAssetEntry>(group.entries))
            {
                if (entry.address.StartsWith("portraits/crew/", StringComparison.Ordinal) &&
                    !entry.address.StartsWith(AddressRoot, StringComparison.Ordinal))
                    settings.RemoveAssetEntry(entry.guid, false);
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { AssetRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = System.IO.Path.GetFileNameWithoutExtension(path);
                AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group, false, false);
                entry.address = AddressRoot + fileName.ToLowerInvariant();
            }
            EditorUtility.SetDirty(group);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log("Registered office crew portrait layers in the remote Addressables group.");
        }
    }
}
