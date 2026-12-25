using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// The re-roll machine at the Company. Every machine builds its own copy, at the same spot beside the sell desk,
    /// when the Company scene loads, so it needs no network object. Holding a Cosmetic piece and pressing E on it asks
    /// the host to re-roll that piece for a fee. The new cosmetic is never the one put in and never one in the closet.
    /// Its look comes from <see cref="MachineModel"/>; if that can't be loaded it is a box painted with the present's color.
    /// </summary>
    internal class RerollMachine : MonoBehaviour
    {
        public static RerollMachine Current { get; private set; }

        /// <summary>Limits of the MachineGap setting, in metres.</summary>
        internal const float MinGap = 0.5f, MaxGap = 10f;
        private const float HalfWidth = 0.5f;        // the machine's own half width, in metres
        private const float FrontStripSide = 1f;     // the strip players sell in reaches this far past each end of the counter
        private const float FrontStripDepth = 4f;    // and this far out from it
        private const float FloorTolerance = 0.4f;   // a floor further than this from the players' floor is a step or a ledge
        private const float WatchEvery = 1f;         // seconds between looks for the Company desk
        private const float HoverRefreshEvery = 0.2f;

        private InteractTrigger trigger;
        private float nextHoverRefresh;

        // ---------- placement ----------

        /// <summary>A hidden object that lives for the whole game and builds the machine whenever the Company desk appears.</summary>
        internal class Watcher : MonoBehaviour
        {
            private float nextCheck;

            private void Update()
            {
                if (Time.unscaledTime < nextCheck) return;
                nextCheck = Time.unscaledTime + WatchEvery;
                if (!Plugin.EnableReroll.Value || Current != null) return;
                var desk = FindObjectOfType<DepositItemsDesk>(); // only exists in the Company scene
                if (desk != null) Build(desk);
            }
        }

        /// <summary>
        /// Where the counter really is. In v81 the DepositItemsDesk component's own transform sits in mid-air about 55 m
        /// from the counter; the trigger where items are put down is on the counter itself.
        /// </summary>
        internal static Transform Anchor(DepositItemsDesk desk) =>
            desk.triggerCollider != null ? desk.triggerCollider.transform
            : desk.triggerScript != null ? desk.triggerScript.transform
            : desk.transform;

        public static void StartWatcher()
        {
            var go = new GameObject("CAS_RerollWatcher") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<Watcher>();
        }

        private static void Build(DepositItemsDesk deskScript)
        {
            var desk = Anchor(deskScript);
            var root = new GameObject("CAS_RerollMachine");
            // Built in the desk's scene, so it goes away when the Company scene unloads.
            root.transform.SetParent(desk.parent, true);
            root.transform.rotation = Quaternion.Euler(0f, desk.eulerAngles.y - 90f, 0f); // turned 90 degrees to its own left (the look chosen in play)
            root.transform.position = FindSpot(deskScript, desk);

            var paint = CosmeticItem.Prefab != null ? CosmeticItem.Prefab.GetComponentInChildren<MeshRenderer>(true) : null;
            if (!MachineModel.Place(root.transform, paint != null ? paint.sharedMaterial : null))
            {
                // Fallback if the bundle didn't load: a box 0.8 x 1.6 x 0.8 m, standing on the floor.
                var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.name = "Body";
                body.transform.SetParent(root.transform, false);
                body.transform.localScale = new Vector3(0.8f, 1.6f, 0.8f);
                body.transform.localPosition = new Vector3(0f, 0.8f, 0f);
                if (paint != null) body.GetComponent<MeshRenderer>().sharedMaterial = paint.sharedMaterial; // HDRP-safe; the primitive's default shader shows pink
            }

            // The interact box, built the way TooManySuits builds its page buttons.
            var triggerGo = new GameObject("Trigger");
            triggerGo.transform.SetParent(root.transform, false);
            triggerGo.transform.localPosition = new Vector3(0f, 1f, 0f);
            var box = triggerGo.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1.2f, 1f);
            box.isTrigger = false;

            var machine = root.AddComponent<RerollMachine>();
            machine.trigger = CreateTrigger(triggerGo);
            machine.trigger.onInteract.AddListener(machine.OnInteract);
            Current = machine;
            Plugin.Log.LogInfo($"Re-roll machine placed at the Company at {root.transform.position}, {Vector3.Distance(root.transform.position, desk.position):0.0} m from the sell desk.");
            CompanyRnDMove.Register(root); // Company R&D 0.19.11 or newer: B moves it, and the spot is kept for everyone
        }

        /// <summary>
        /// Where the machine stands. The counter's own shape decides, not its axes (on v81's Gordion the trigger's +x points
        /// away from the players, into the building): its long side, and which face is the players' (the one towards the
        /// ship). The machine goes beside the counter, MachineGap metres past its end, against the counter's wall, and no
        /// spot it tries is in the strip in front of the counter (the counter's length plus 1 m each side, out to 4 m from it).
        /// </summary>
        private static Vector3 FindSpot(DepositItemsDesk deskScript, Transform desk)
        {
            var sor = StartOfRound.Instance;
            int mask = sor != null ? sor.collidersAndRoomMaskAndDefault : ~0;
            Counter(deskScript, desk, out var c, out var along, out var front, out float halfLen, out float halfDepth);
            var ship = sor != null && sor.elevatorTransform != null ? sor.elevatorTransform.position : c + front;
            // the floor players stand on in front of the counter
            float floorY = c.y - 1.5f;
            var ahead = c + front * (halfDepth + 1f);
            if (Physics.Raycast(new Vector3(ahead.x, c.y + 0.5f, ahead.z), Vector3.down, out var f, 6f, mask, QueryTriggerInteraction.Ignore)) floorY = f.point.y;

            float gap = Mathf.Clamp(Plugin.MachineGap.Value, MinGap, MaxGap);
            var tries = new List<(float side, float sideways, float outward)>();
            foreach (float more in new[] { 0f, 1f, 2f, 3.5f, 5f })
                foreach (float side in new[] { 1f, -1f })
                    foreach (float outward in new[] { 0.7f, 1.5f, 2.5f })
                        tries.Add((side, halfLen + gap + HalfWidth + more, outward));
            Plugin.Log.LogInfo($"Re-roll machine: the counter is at {c}, {halfLen * 2f:0.0} m long, its players' side faces {front} (towards the ship at {ship}); floor in front at y {floorY:0.00}; machine at least {gap:0.0} m past the counter's end.");
            for (int i = 0; i < tries.Count; i++)
            {
                var t = tries[i];
                var p = c + along * (t.side * t.sideways) + front * (halfDepth + t.outward);
                if (InFrontOfCounter(p, c, along, front, halfLen, halfDepth)) continue; // never, by the numbers above; kept as the rule
                if (!Physics.Raycast(new Vector3(p.x, Mathf.Max(c.y, floorY + 1.5f), p.z), Vector3.down, out var floor, 5f, mask, QueryTriggerInteraction.Ignore)) continue;
                if (Mathf.Abs(floor.point.y - floorY) > FloorTolerance) continue; // not the players' floor (a step, the counter's back room, a ledge)
                var centre = floor.point + Vector3.up * 0.95f;
                if (Physics.CheckBox(centre, new Vector3(0.4f, 0.75f, 0.4f), Quaternion.LookRotation(front), mask, QueryTriggerInteraction.Ignore)) continue;
                Plugin.Log.LogInfo($"Re-roll machine: beside the counter, {t.sideways - halfLen - HalfWidth:0.0} m past its {(t.side > 0 ? "one" : "other")} end, {t.outward:0.0} m out from it (try {i + 1} of {tries.Count}).");
                return floor.point;
            }
            var last = c + along * (halfLen + gap + HalfWidth) + front * (halfDepth + 0.7f);
            Plugin.Log.LogWarning($"Re-roll machine: found no clear floor beside the counter; standing it at {last} anyway (still off the counter's front). Move it with B if Company R&D is installed.");
            return new Vector3(last.x, floorY, last.z);
        }

        /// <summary>The counter where items are put down: its middle, its long side (along), the way its players' face points
        /// (front, towards the ship), and its half length and half depth, all flat.</summary>
        internal static void Counter(DepositItemsDesk deskScript, Transform desk, out Vector3 centre, out Vector3 along, out Vector3 front, out float halfLen, out float halfDepth)
        {
            var col = deskScript.triggerCollider != null ? deskScript.triggerCollider : desk.GetComponent<Collider>();
            var tr = col != null ? col.transform : desk;
            centre = col != null ? col.bounds.center : desk.position;
            Vector3 a = Flat(tr.right), b = Flat(tr.forward);
            float la = 0.7f, lb = 0.7f; // a counter about 1.4 m square if its shape can't be read
            if (col is BoxCollider box)
            {
                la = Mathf.Abs(box.size.x * tr.lossyScale.x) / 2f;
                lb = Mathf.Abs(box.size.z * tr.lossyScale.z) / 2f;
                centre = box.transform.TransformPoint(box.center);
            }
            else if (col != null)
            {
                a = Vector3.right; b = Vector3.forward;
                la = col.bounds.extents.x; lb = col.bounds.extents.z;
            }
            if (la >= lb) { along = a; halfLen = la; front = b; halfDepth = lb; }
            else { along = b; halfLen = lb; front = a; halfDepth = la; }
            var sor = StartOfRound.Instance;
            var toward = sor != null && sor.elevatorTransform != null ? sor.elevatorTransform.position - centre : front;
            if (Vector3.Dot(Flat(toward), front) < 0f) front = -front;
        }

        /// <summary>The strip players use to sell: in front of the counter, its length plus 1 m each side, out to 4 m.</summary>
        internal static bool InFrontOfCounter(Vector3 p, Vector3 c, Vector3 along, Vector3 front, float halfLen, float halfDepth)
        {
            var d = p - c;
            float s = Mathf.Abs(Vector3.Dot(d, along)), o = Vector3.Dot(d, front);
            return s < halfLen + FrontStripSide + HalfWidth && o > -halfDepth && o < halfDepth + FrontStripDepth;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        private static InteractTrigger CreateTrigger(GameObject go)
        {
            Sprite icon = null;
            var terminal = FindObjectOfType<Terminal>();
            var terminalTrigger = terminal != null ? terminal.GetComponent<InteractTrigger>() : null;
            if (terminalTrigger != null) icon = terminalTrigger.hoverIcon;

            var t = go.AddComponent<InteractTrigger>();
            t.gameObject.tag = "InteractTrigger";
            t.gameObject.layer = LayerMask.NameToLayer("InteractableObject");
            t.interactable = false;
            t.oneHandedItemAllowed = true;
            t.twoHandedItemAllowed = false;
            t.holdInteraction = false;
            t.interactCooldown = false;
            t.onInteract = new InteractEvent();
            t.onInteractEarly = new InteractEvent();
            t.onCancelAnimation = new InteractEvent();
            t.onStopInteract = new InteractEvent();
            t.holdingInteractEvent = new InteractEventFloat();
            t.hoverTip = "";
            t.disabledHoverTip = "Hold a cosmetic to re-roll it";
            t.hoverIcon = icon;
            t.disabledHoverIcon = icon;
            return t;
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        // ---------- use ----------

        /// <summary>The hover text follows what the local player holds.</summary>
        private void Update()
        {
            if (trigger == null || Time.unscaledTime < nextHoverRefresh) return;
            nextHoverRefresh = Time.unscaledTime + HoverRefreshEvery;
            var me = StartOfRound.Instance?.localPlayerController;
            var piece = me?.currentlyHeldObjectServer as CosmeticScrap;
            trigger.interactable = piece != null;
            trigger.hoverTip = $"Re-roll cosmetic (${Plugin.RerollFee.Value}) : [E]";
        }

        private void OnInteract(PlayerControllerB player)
        {
            var me = StartOfRound.Instance?.localPlayerController;
            if (player == null || player != me) return;
            var piece = me.currentlyHeldObjectServer as CosmeticScrap;
            if (piece == null) return;
            Net.RequestReroll(piece);
        }

        /// <summary>Host check that the player is really at this machine.</summary>
        public static bool InReach(PlayerControllerB p) =>
            Current != null && p != null &&
            Vector3.Distance(p.transform.position, Current.transform.position) <= Mathf.Max(1f, Plugin.MachineReach.Value);
    }
}
