using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Pandamonium.EditorTools
{
    /// <summary>
    /// Makes the editor's Play button start the game straight away: Play always begins in
    /// Pandamonium.unity, and the scene is opened when the project loads on an empty scene.
    /// </summary>
    [InitializeOnLoad]
    public static class OpenGameScene
    {
        static OpenGameScene()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += Setup;
        }

        static void Setup()
        {
            SceneAsset scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(PandamoniumSceneBuilder.ScenePath);
            if (scene == null) return;

            EditorSceneManager.playModeStartScene = scene;

            // A fresh checkout opens on an empty "Untitled" scene: show the game scene instead.
            if (string.IsNullOrEmpty(EditorSceneManager.GetActiveScene().path) && !EditorSceneManager.GetActiveScene().isDirty)
                EditorSceneManager.OpenScene(PandamoniumSceneBuilder.ScenePath);
        }
    }
}
