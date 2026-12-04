using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Polaris.Editor
{
    public static class FieldNavigationBaker
    {
        [MenuItem("Polaris/Bake Field Trial Navigation")]
        public static void Bake()
        {
            var field = Object.FindAnyObjectByType<FieldTrial>();
            if (!field || Application.isPlaying || field.gameObject.scene.path != "Assets/Scenes/FieldTrial.unity")
                throw new System.InvalidOperationException("Open FieldTrial in Edit mode before baking navigation.");

            var basin = field.sampleCanister.transform.parent;
            var bounds = basin.Find("Survey terrain").GetComponent<Collider>().bounds;
            bounds.Expand(new Vector3(0, 12, 0));
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(basin, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
                new List<NavMeshBuildMarkup>(), sources);
            sources.RemoveAll(source => source.component is Collider collider &&
                (collider.isTrigger || collider.gameObject == field.sampleCanister));

            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.65f;
            settings.agentHeight = 1.35f;
            settings.agentClimb = 0.22f;
            var data = field.rules.fieldNavigation;
            if (!data)
            {
                data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                if (!data) throw new System.InvalidOperationException("No navigable field geometry.");
                AssetDatabase.CreateAsset(data, "Assets/Polaris/Creatures/Field Navigation.asset");
                field.rules.fieldNavigation = data;
                EditorUtility.SetDirty(field.rules);
            }
            else if (!NavMeshBuilder.UpdateNavMeshData(data, settings, sources, bounds))
                throw new System.InvalidOperationException("Field navigation bake failed.");
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
        }
    }
}
