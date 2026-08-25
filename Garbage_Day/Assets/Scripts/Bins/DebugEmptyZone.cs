using System.Collections;
using UnityEngine;

namespace GarbageDay.Bins
{
    /// <summary>
    /// Stage 4 test rig: a trigger volume that empties any FULL bin pushed into it.
    ///
    /// This exists purely to exercise the state machine before the truck exists. Stage 7
    /// replaces it with the truck's RearCollectionPoint, which will be a proper
    /// IInteractable requiring a button press. Delete this then.
    ///
    /// It deliberately does NOT check whether a bin is already empty before calling
    /// TryEmpty - the whole point is to prove the bin refuses on its own. Push the same
    /// bin through twice and the second attempt should be rejected.
    ///
    /// Note the visual marker is real geometry, not a Gizmo. Gizmos only draw in the
    /// Scene view, so a Gizmo-only zone is invisible in the Game view and in a build -
    /// which makes it useless for actually playing the test.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class DebugEmptyZone : MonoBehaviour
    {
        [Header("Feedback")]
        [Tooltip("Log every bin that enters, including ones already empty. Default ON.\n\n" +
                 "The rejection message is the interesting one - it's the proof that a " +
                 "bin can't be counted twice.")]
        [SerializeField] private bool logResults = true;

        [Tooltip("Colour the marker flashes when a bin is successfully emptied. " +
                 "Default green.")]
        [SerializeField] private Color successColour = new Color(0.25f, 1f, 0.45f);

        [Tooltip("Colour the marker flashes when a bin was ALREADY empty and got " +
                 "refused. Default amber.\n\n" +
                 "Deliberately not red - a refusal is correct behaviour, not an error.")]
        [SerializeField] private Color refusedColour = new Color(1f, 0.65f, 0.15f);

        [Tooltip("Resting glow colour of the marker. Default cyan.")]
        [SerializeField] private Color idleColour = new Color(0.25f, 0.75f, 1f);

        [Tooltip("How long the flash stays at FULL brightness, in seconds. Default 1.2.\n\n" +
                 "This is the part you actually read. You're usually looking at the bin " +
                 "or turning away when it triggers, so it needs to survive a glance back.\n" +
                 "Raise if you're still missing it; lower if two quick attempts blur into one.")]
        [SerializeField] private float flashHoldTime = 1.2f;

        [Tooltip("How long the flash takes to fade back to idle after the hold, in " +
                 "seconds. Default 0.9.\n\n" +
                 "Fading rather than cutting makes the whole flash read as roughly twice " +
                 "as long as the hold alone, without it feeling like the colour is stuck.\n" +
                 "Set to 0 for an abrupt cut.")]
        [SerializeField] private float flashFadeTime = 0.9f;

        [Tooltip("Brightness multiplier on the emission colour. Default 2.5.\n\n" +
                 "Higher makes the marker glow harder, which matters because it has to " +
                 "read against a dark road surface.")]
        [SerializeField] private float glowIntensity = 2.5f;

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private Coroutine _flash;

        private void Awake()
        {
            // Found rather than wired, so the marker keeps working if you rebuild or
            // restyle its geometry without touching this component.
            _renderers = GetComponentsInChildren<Renderer>();
            _block = new MaterialPropertyBlock();
            SetGlow(idleColour);
        }

        private void Reset()
        {
            // Runs when the component is first added. A non-trigger collider here would
            // block bins instead of detecting them.
            GetComponent<BoxCollider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            // GetComponentInParent because the collider sits on the bin root, but a model
            // swap could easily put colliders on children instead.
            var bin = other.GetComponentInParent<Collect.Collectable>();
            if (bin == null) return;

            // TryDeliver rather than TryEmpty, so the zone works on bags too.
            bool emptied = bin.TryDeliver();

            if (logResults)
            {
                Debug.Log(emptied
                    ? $"[EmptyZone] Emptied '{bin.name}'."
                    : $"[EmptyZone] '{bin.name}' was already empty - not counted again.", bin);
            }

            if (_flash != null) StopCoroutine(_flash);
            _flash = StartCoroutine(FlashRoutine(emptied ? successColour : refusedColour));
        }

        private IEnumerator FlashRoutine(Color colour)
        {
            SetGlow(colour);

            if (flashHoldTime > 0f)
                yield return new WaitForSeconds(flashHoldTime);

            // Ease back to idle rather than cutting. The tail reads as part of the
            // flash, so the whole thing feels roughly twice as long as the hold without
            // the colour appearing to get stuck on.
            if (flashFadeTime > 0f)
            {
                float elapsed = 0f;
                while (elapsed < flashFadeTime)
                {
                    elapsed += Time.deltaTime;
                    SetGlow(Color.Lerp(colour, idleColour, elapsed / flashFadeTime));
                    yield return null;
                }
            }

            SetGlow(idleColour);
            _flash = null;
        }

        /// <summary>
        /// Tints emission only, leaving base colour alone - the translucent volume needs
        /// its alpha preserved, and driving _BaseColor here would flatten it.
        ///
        /// MaterialPropertyBlock rather than renderer.material, so this doesn't clone a
        /// material instance per object at runtime.
        /// </summary>
        private void SetGlow(Color colour)
        {
            if (_renderers == null) return;

            Color emission = colour * glowIntensity;

            foreach (Renderer r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor("_EmissionColor", emission);
                r.SetPropertyBlock(_block);
            }
        }

        private void OnDrawGizmos()
        {
            // Scene-view convenience only. The real in-game marker is the child geometry.
            var box = GetComponent<BoxCollider>();
            if (box == null) return;

            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(idleColour.r, idleColour.g, idleColour.b, 0.9f);
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
