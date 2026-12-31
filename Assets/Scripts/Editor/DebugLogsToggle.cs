using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Turns the "Enable Debug Logs" switch of every project script on or off
/// at once: in the open scenes and in all prefabs under Assets.
/// Tools > Lighthouse Keeper > Debug Logs.
/// </summary>
public static class DebugLogsToggle
{
    private const string FieldName = "enableDebugLogs";
    private const string MenuRoot = "Tools/Lighthouse Keeper/Debug Logs/";

    [MenuItem(MenuRoot + "Turn On")]
    private static void TurnOn() => SetAll(true);

    [MenuItem(MenuRoot + "Turn Off")]
    private static void TurnOff() => SetAll(false);

    [MenuItem(MenuRoot + "Report")]
    private static void Report()
    {
        int on = 0;
        int off = 0;
        var onList = new List<string>();

        foreach (MonoBehaviour behaviour in SceneBehaviours())
        {
            SerializedProperty property = new SerializedObject(behaviour).FindProperty(FieldName);

            if (property == null || property.propertyType != SerializedPropertyType.Boolean)
                continue;

            if (property.boolValue)
            {
                on++;
                onList.Add($"{behaviour.gameObject.name} ({behaviour.GetType().Name})");
            }
            else
            {
                off++;
            }
        }

        Debug.Log($"[DebugLogsToggle] Open scenes: {on} components log, {off} are quiet.\n" +
                  string.Join("\n", onList));
    }

    [MenuItem(MenuRoot + "Turn On", true)]
    [MenuItem(MenuRoot + "Turn Off", true)]
    private static bool CanChange() => !EditorApplication.isPlayingOrWillChangePlaymode;

    private static void SetAll(bool enabled)
    {
        int sceneChanges = 0;

        foreach (MonoBehaviour behaviour in SceneBehaviours())
        {
            if (Apply(behaviour, enabled, true))
            {
                sceneChanges++;
                EditorSceneManager.MarkSceneDirty(behaviour.gameObject.scene);
            }
        }

        int prefabChanges = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

            if (prefab == null)
                continue;

            bool changed = false;

            foreach (MonoBehaviour behaviour in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                changed |= Apply(behaviour, enabled, false);

            if (changed)
            {
                EditorUtility.SetDirty(prefab);
                prefabChanges++;
            }
        }

        if (prefabChanges > 0)
            AssetDatabase.SaveAssets();

        Debug.Log($"[DebugLogsToggle] Debug logs turned {(enabled ? "ON" : "OFF")}: " +
                  $"{sceneChanges} scene components, {prefabChanges} prefabs changed. " +
                  "Save the scene to keep the change.");
    }

    private static bool Apply(MonoBehaviour behaviour, bool enabled, bool undo)
    {
        if (behaviour == null)
            return false;

        SerializedObject serialized = new SerializedObject(behaviour);
        SerializedProperty property = serialized.FindProperty(FieldName);

        if (property == null ||
            property.propertyType != SerializedPropertyType.Boolean ||
            property.boolValue == enabled)
        {
            return false;
        }

        property.boolValue = enabled;

        if (undo)
            serialized.ApplyModifiedProperties();
        else
            serialized.ApplyModifiedPropertiesWithoutUndo();

        return true;
    }

    private static IEnumerable<MonoBehaviour> SceneBehaviours()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);

            if (!scene.isLoaded)
                continue;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    yield return behaviour;
            }
        }
    }
}
