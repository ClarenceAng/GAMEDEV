using System;
using UnityEditor;
using UnityEngine;
using static Pandamonium.EditorTools.BuildKit;
using Object = UnityEngine.Object;

namespace Pandamonium.EditorTools
{
    public static partial class PandamoniumSceneBuilder
    {
        /// <summary>
        /// Makes the song import as uncompressed PCM, decompressed and preloaded: no decode work or
        /// load delay when the run starts, and sample-exact positions for PlayScheduled.
        /// </summary>
        static AudioClip PrepareSongClip()
        {
            var importer = AssetImporter.GetAtPath(SongPath) as AudioImporter
                ?? throw new InvalidOperationException("Missing " + SongPath + " (run Tools/generate_audio.py)");
            var settings = importer.defaultSampleSettings;
            if (settings.loadType != AudioClipLoadType.DecompressOnLoad ||
                settings.compressionFormat != AudioCompressionFormat.PCM ||
                !settings.preloadAudioData || importer.loadInBackground)
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.PCM;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.loadInBackground = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(SongPath)
                ?? throw new InvalidOperationException("Could not load " + SongPath);
        }

        /// <summary>The note: a lane-coloured puck (colour set per note at runtime) with a cream centre.</summary>
        static RhythmNote BuildNotePrefab()
        {
            EnsureFolder("Assets/Prefabs");
            var root = new GameObject("Note");
            var body = Shape("Body", Cylinder, Mat("Note", Color.white, 0.25f), root.transform,
                Vector3.zero, new Vector3(0.9f, 0.12f, 0.9f));
            Shape("Cap", Cylinder, Mat("NoteCap", Cream, 0.3f), root.transform,
                new Vector3(0f, 0.035f, 0f), new Vector3(0.5f, 0.07f, 0.5f));
            var note = root.AddComponent<RhythmNote>();
            Set(note, "body", body.GetComponent<MeshRenderer>());

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, NotePrefabPath)
                ?? throw new InvalidOperationException("Could not save " + NotePrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<RhythmNote>();
        }
    }
}
