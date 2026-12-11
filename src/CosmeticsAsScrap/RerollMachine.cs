using GameNetcodeStuff;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// The re-roll machine at the Company. Every machine builds its own copy, at the same spot beside the sell desk,
    /// when the Company scene loads, so it needs no network object. Holding a Cosmetic piece and pressing E on it asks
    /// the host to re-roll that piece for a fee. The new cosmetic is never the one put in and never one in the closet.
    /// Placeholder look: a box painted with the present's color. Swap in a real model later (see DESIGN.md).
    /// </summary>
    internal class RerollMachine : MonoBehaviour
    {
        public static RerollMachine Current { get; private set; }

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
                nextCheck = Time.unscaledTime + 1f;
                if (!Plugin.EnableReroll.Value || Current != null) return;
                var desk = FindObjectOfType<DepositItemsDesk>(); // GUESS (v81 name): only exists in the Company scene
                if (desk != null) Build(desk.transform);
            }
        }

        public static void StartWatcher()
        {
            var go = new GameObject("CAS_RerollWatcher") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<Watcher>();
        }

        private static void Build(Transform desk)
        {
            var root = new GameObject("CAS_RerollMachine");
            // Built in the desk's scene, so it goes away when the Company scene unloads.
            root.transform.SetParent(desk.parent, true);
            root.transform.position = desk.TransformPoint(ParseVector(Plugin.MachineOffset.Value, new Vector3(2.5f, 0f, 0f)));
            root.transform.rotation = desk.rotation;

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

            // The interact box, the way TooManySuits builds its page buttons (proven to work in v81-era LC).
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
            Plugin.Log.LogInfo("Re-roll machine placed at the Company.");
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
            nextHoverRefresh = Time.unscaledTime + 0.2f;
            var me = StartOfRound.Instance?.localPlayerController;
            var piece = me?.currentlyHeldObjectServer as CosmeticScrap; // GUESS (v81 name)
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

        private static Vector3 ParseVector(string s, Vector3 fallback)
        {
            var parts = (s ?? "").Split(',');
            if (parts.Length != 3) return fallback;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var ns = System.Globalization.NumberStyles.Float;
            if (float.TryParse(parts[0].Trim(), ns, ci, out float x) &&
                float.TryParse(parts[1].Trim(), ns, ci, out float y) &&
                float.TryParse(parts[2].Trim(), ns, ci, out float z))
                return new Vector3(x, y, z);
            return fallback;
        }
    }
}
