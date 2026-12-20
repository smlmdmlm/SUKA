using System.Collections;
using UnityEngine;
using NWH.VehiclePhysics2;

namespace Apocars
{
    // Only installed on recalled items. Let CheckTag see the original prefab
    // body when it starts. Never copy a mounted body's flags to a loose item.
    internal sealed class GaragePartPhysics : MonoBehaviour
    {
        private Rigidbody original;
        private bool compound;
        private float mass, drag, angularDrag;
        private RigidbodyConstraints constraints;
        private int revision;
        private Transform socket;
        private string looseTag;
        private int looseLayer;

        private PlayMakerFSM CheckTag()
        {
            foreach (var f in GetComponents<PlayMakerFSM>())
                if (f != null && f.FsmName == "CheckTag") return f;
            return null;
        }

        private void Trace(string phase)
        {
            if (!Plugin.VerboseLog.Value) return;
            var body = GetComponent<Rigidbody>();
            var state = CheckTag()?.Fsm?.ActiveStateName;
            Plugin.Log.LogInfo($"Garage part {name} {phase}: parent={transform.parent?.name ?? "world"} " +
                $"tag={gameObject.tag} layer={gameObject.layer} active={gameObject.activeSelf} " +
                $"CheckTag={state} body={(body == null ? "missing" : body.isKinematic ? "fixed" : "dynamic")}");
        }

        internal void Prepare(bool noBody, bool dynamicBody, GameObject template)
        {
            socket = transform.parent;
            looseTag = template.tag == "vehPart" ? "vehPartRemoved" : template.tag;
            // Actual mounts use layer 8. The pickup code switches to layer 9
            // when it takes the item, independently of the CheckTag FSM.
            looseLayer = template.layer == 8 ? 9 : template.layer;
            gameObject.layer = 8;
            compound = noBody;
            original = GetComponent<Rigidbody>();
            if (original == null) return;
            mass = original.mass;
            drag = original.drag;
            angularDrag = original.angularDrag;
            constraints = original.constraints;
            // Keep the part on its mount until the first native Start pass.
            original.isKinematic = noBody || !dynamicBody;
        }

        private IEnumerator Start()
        {
            int ticket = revision;
            yield return null;
            if (ticket != 0 || revision != ticket || original == null ||
                transform.parent == null || !CompareTag("vehPart")) yield break;
            // Only remove the template body if the stored part was a compound
            // collider. Never remove a replacement created by the game.
            if (compound && original.isKinematic) Destroy(original);
        }

        private void OnTransformParentChanged()
        {
            ++revision;
            // An inactive item cannot run its own coroutine. The host can observe
            // the completed handoff even if the game temporarily hides the part.
            if (Plugin.Host != null && Plugin.Host.isActiveAndEnabled)
                Plugin.Host.StartCoroutine(Settle(revision));
            else if (isActiveAndEnabled) StartCoroutine(Settle(revision));
        }

        private IEnumerator Settle(int ticket)
        {
            // Register before the next physics step, including on player rigs
            // whose Hand is outside the usual Player hierarchy.
            if (transform.parent != null && transform.parent.name == "Hand")
                HeldPartContacts.Watch(transform.parent);
            // Parent, tag, body and fitted mesh changes can span several callbacks.
            yield return null;
            yield return null;
            if (this == null || ticket != revision) yield break;
            Trace("settled");
            var parent = transform.parent;
            bool held = parent != null && parent.name == "Hand";
            if (parent != null && !held)
            {
                if (parent.name == "PhysicsLock") yield break;
                var car = GetComponentInParent<VehicleController>();
                if (car == null || !car.gameObject.activeInHierarchy) yield break;
                // Only a previously confirmed socket can promote a loose item.
                // A player, inventory, or cargo parent is never an attachment.
                if (transform.parent == socket && socket.gameObject.activeInHierarchy &&
                    (CompareTag("vehPart") || gameObject.tag == looseTag || gameObject.tag == "vehPartRemoved"))
                {
                    if (!CompareTag("vehPart")) gameObject.tag = "vehPart";
                    if (!gameObject.activeSelf) gameObject.SetActive(true);
                }
                if (isActiveAndEnabled && CompareTag("vehPart") && ticket == revision)
                {
                    socket = transform.parent;
                    gameObject.layer = 8;
                    // Healthy native mounts have already run their attach actions.
                    // Replaying them can apply wheel or suspension setup twice.
                    if (CheckTag()?.Fsm?.ActiveStateName != "vehPart" || (compound && GetComponent<Rigidbody>() != null))
                    {
                        Library.QueueRefit(gameObject, .1f);
                        Trace("refit queued");
                    }
                }
                yield break;
            }

            if (!isActiveAndEnabled || (!held && GetComponent<Joint>() != null)) yield break;
            // A normal held object belongs to the game's grip logic. Repair
            // only the proven stale transition from a mounted item to Hand.
            if (held && !CompareTag("vehPart")) yield break;
            var body = GetComponent<Rigidbody>();
            bool broken = body == null || body.isKinematic || !body.detectCollisions ||
                !body.useGravity || body.constraints == RigidbodyConstraints.FreezeAll;
            if (!broken && !CompareTag("vehPart")) yield break;

            // Re-enter the same tag dispatch used by a newly spawned loose item.
            // A body alone can fall and collide while still logically installed.
            if (CompareTag("vehPart") || gameObject.tag == "vehPartRemoved" || gameObject.tag == looseTag)
            {
                try
                {
                    if (CompareTag("vehPart")) gameObject.tag = looseTag;
                    gameObject.layer = looseLayer;
                    var check = CheckTag();
                    var fsm = check?.Fsm;
                    if (fsm != null && fsm.Initialized)
                    {
                        if (!check.enabled) check.enabled = true;
                        string target = held && fsm.GetState("vehPartRemoved") != null
                            ? "vehPartRemoved" : fsm.StartState;
                        if (string.IsNullOrEmpty(target) || target == "vehPart" || fsm.GetState(target) == null)
                            target = gameObject.tag;
                        if (target != "vehPart" && fsm.GetState(target) != null) fsm.SetState(target);
                    }
                }
                catch (System.Exception ex) { Plugin.Log.LogWarning("Garage loose state " + name + ": " + ex.Message); }
                yield return null;
                if (this == null || ticket != revision || !isActiveAndEnabled ||
                    transform.parent != parent) yield break;
                Trace("loose state");
                body = GetComponent<Rigidbody>();
            }
            // Never force gravity, wake, or replace a held body's constraints.
            if (held || mass <= 0 || GetComponent<Joint>() != null) yield break;
            if (body == null)
            {
                body = gameObject.AddComponent<Rigidbody>();
                body.mass = mass;
                body.drag = drag;
                body.angularDrag = angularDrag;
                body.constraints = constraints;
            }
            else if (!body.isKinematic && body.detectCollisions && body.useGravity &&
                body.constraints != RigidbodyConstraints.FreezeAll) yield break;

            if (body.constraints == RigidbodyConstraints.FreezeAll)
                body.constraints = RigidbodyConstraints.None;
            body.isKinematic = false;
            body.detectCollisions = true;
            body.useGravity = true;
            body.WakeUp();
            if (Plugin.VerboseLog.Value) Plugin.Log.LogInfo("Garage restored loose physics: " + name);
        }
    }
}
