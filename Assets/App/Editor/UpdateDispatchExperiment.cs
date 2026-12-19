#if UNITY_EDITOR
using System;
using System.IO;
using UdonSharp;
using UdonSharp.Compiler;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDK3.Components;

namespace App.AppEditor
{
    public static class UpdateDispatchExperiment
    {
        public const string ScenePath = "Assets/App/World/Scenes/UpdateDispatchExperiment.unity";
        private const string ProgramDir = "Assets/App/World/UdonSharp/";
        private const int Capacity = 512;

        [MenuItem("Tools/Update Dispatch Experiment/Create Scene")]
        public static void CreateScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
                || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Wait for Edit Mode and leave Prefab Mode.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Preserve unsaved scenes before continuing.");
            if (File.Exists(ScenePath))
                throw new InvalidOperationException("The experiment scene already exists. Open it instead.");

            var programs = new[]
            {
                EnsureProgram<UpdateDispatchItem>(),
                EnsureProgram<UpdateDispatchGatedItem>(),
                EnsureProgram<UpdateDispatchTickItem>(),
                EnsureProgram<UpdateDispatchManager>(),
                EnsureProgram<UpdateDispatchRotation>(),
                EnsureProgram<UpdateDispatchBenchmark>()
            };
            UdonSharpCompilerV1.CompileSync(new UdonSharpCompileOptions { IsEditorBuild = true });
            foreach (var program in programs)
                if (program.SerializedProgramAsset == null || program.SerializedProgramAsset.RetrieveProgram() == null)
                    throw new InvalidOperationException("Missing compiled Udon program for " + program.name);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new IOException("Failed to create the experiment scene.");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0, -0.1f, 0);
            floor.transform.localScale = new Vector3(10, 0.2f, 10);
            var world = new GameObject("VRCWorld").AddComponent<VRCSceneDescriptor>();
            world.gameObject.AddComponent<VRC.Core.PipelineManager>();
            var spawn = new GameObject("Spawn").transform;
            spawn.position = new Vector3(0, 0.1f, -3);
            world.spawns = new[] { spawn };

            var benchmark = new GameObject("Update Dispatch Benchmark").AddUdonSharpComponent<UpdateDispatchBenchmark>();
            benchmark.Manager = new GameObject("Update Manager").AddUdonSharpComponent<UpdateDispatchManager>();
            benchmark.Rotation = new GameObject("Rotate After Updates").AddUdonSharpComponent<UpdateDispatchRotation>();
            benchmark.Rotation.Benchmark = benchmark;
            benchmark.Slots = new GameObject[Capacity];
            benchmark.Direct = new UpdateDispatchItem[Capacity];
            benchmark.Gated = new UpdateDispatchGatedItem[Capacity];
            benchmark.TickItems = new UpdateDispatchTickItem[Capacity];

            var slots = new GameObject("Item Slots").transform;
            for (int i = 0; i < Capacity; i++)
            {
                var slot = new GameObject($"Slot {i:000}");
                slot.transform.SetParent(slots, false);
                benchmark.Slots[i] = slot;
                benchmark.Direct[i] = slot.AddUdonSharpComponent<UpdateDispatchItem>();
                benchmark.Gated[i] = slot.AddUdonSharpComponent<UpdateDispatchGatedItem>();
                benchmark.TickItems[i] = slot.AddUdonSharpComponent<UpdateDispatchTickItem>();
            }

            // Only the rotation driver needs to stay disabled before the first case. All slot
            // VMs get a chance to initialize regardless of when their first measured case runs.
            benchmark.Rotation.enabled = false;
            UdonSharpEditorUtility.GetBackingUdonBehaviour(benchmark.Rotation).enabled = false;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Failed to save the experiment scene.");
            AssetDatabase.SaveAssets();
        }

        private static UdonSharpProgramAsset EnsureProgram<T>() where T : UdonSharpBehaviour
        {
            string path = ProgramDir + typeof(T).Name;
            var program = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path + ".asset");
            if (program != null) return program;

            program = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
            program.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(path + ".cs");
            program.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
            AssetDatabase.CreateAsset(program, path + ".asset");
            return program;
        }
    }
}
#endif
