using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Apocars
{
    public sealed partial class FittedModel
    {
        private List<(Collider collider, Mesh mesh)> bumperTargets;

        // The game routes removal through the item root. A bumper's only solid
        // can be that target. Leave native colliders under the game's control
        // and give each protruding custom shape the same root trigger as a
        // removable part. The temporary components are owned by this fit only.
        private void FitBumperTargets(GameObject item, Collider[] shapes)
        {
            if (bumperTargets == null) bumperTargets = new List<(Collider, Mesh)>();
            foreach (var shape in shapes)
            {
                if (shape == null || shape.isTrigger) continue;
                var target = Part.AddLookShape(item, shape, null);
                if (target == null)
                {
                    shape.enabled = false;
                    continue;
                }
                bumperTargets.Add((target, (target as MeshCollider)?.sharedMesh));
                target.hideFlags = HideFlags.DontSaveInBuild | HideFlags.DontSaveInEditor;
                // Keep physical contact, but do not let the child intercept a
                // default ray aimed at the donor's removal control.
                shape.gameObject.layer = 2;  // Unity Ignore Raycast
            }
            if (Plugin.VerboseLog.Value)
                Plugin.Log.LogInfo($"{item.name}: {bumperTargets.Count} bumper removal targets, stock colliders retained");
        }

        private void ClearBumperTargets()
        {
            if (bumperTargets == null) return;
            foreach (var target in bumperTargets)
            {
                if (target.collider != null)
                {
                    target.collider.enabled = false;
                    Object.Destroy(target.collider);
                }
                if (target.mesh != null) Object.Destroy(target.mesh);
            }
            bumperTargets.Clear();
        }
    }
}
