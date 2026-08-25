using UnityEngine;
using GarbageDay.Collect;

namespace GarbageDay.Bins
{
    /// <summary>
    /// The rubbish inside one bin: spawns it, keeps it stowed, and tips it out when the
    /// bin is emptied.
    ///
    /// Driven entirely by GarbageBin's existing Emptied and Refilled events, so the bin
    /// itself needed no knowledge of trash. Emptying at the truck, emptying via the debug
    /// zone, and a networked empty at Stage 13 all trigger this the same way, because they
    /// all go through TryEmpty.
    /// </summary>
    public class BinContents : MonoBehaviour
    {
        [Header("Setup")]
        [Tooltip("What this rubbish lives inside. Auto-assigned to the bin or bag on " +
                 "this object or its parents.\n\n" +
                 "Typed as Collectable rather than GarbageBin, so the same component " +
                 "fills a trash bag as well. It listens for Spilled and Delivered, and " +
                 "neither of those cares what it's inside.")]
        [SerializeField] private Collectable bin;

        [Tooltip("Empty transform the pieces are parked under while stowed. Auto-assigned " +
                 "to the TrashHolder child.")]
        [SerializeField] private Transform stowRoot;

        [Tooltip("Pieces created at startup. Default 12.\n\n" +
                 "Only ever active for the couple of seconds between tipping and " +
                 "despawning, so this is a visual-density dial, not a performance one. " +
                 "12 pieces across 8 bins is 96 objects total and at most ~12 simulating " +
                 "at once.\n\n" +
                 "Past about 30 a single tip starts to look like a landslide.")]
        [Range(0, 40)]
        [SerializeField] private int pieceCount = 12;

        [Header("Piece shape")]
        [Tooltip("Smallest piece edge length, in metres. Default 0.09.")]
        [SerializeField] private float minPieceSize = 0.09f;

        [Tooltip("Largest piece edge length, in metres. Default 0.17.\n\n" +
                 "Must stay well under the bin's internal width (0.58) or pieces visibly " +
                 "poke through the sides while stowed.")]
        [SerializeField] private float maxPieceSize = 0.17f;

        [Tooltip("Mass of each piece, in kg. Default 0.6.\n\n" +
                 "Deliberately light. Heavy debris bouncing around the hopper shoves the " +
                 "truck, and a 3.5-tonne truck being nudged by litter looks broken.")]
        [SerializeField] private float pieceMass = 0.6f;

        [Header("When it spills")]
        [Tooltip("Spill when the bin is knocked over. Default ON.\n\n" +
                 "This is the main one: throw a bin badly, clip it with the truck, or " +
                 "drop it down a kerb, and it dumps its load on the street.\n\n" +
                 "Note spilling does NOT empty the bin for route purposes - you've made a " +
                 "mess, not done the job. The bin still has to reach the truck.")]
        [SerializeField] private bool spillOnKnockOver = true;

        [Tooltip("Also spill loose rubbish when tipped into the truck hopper. Default OFF.\n\n" +
                 "Off because the truck is where rubbish is supposed to go - it doesn't " +
                 "need to be seen tumbling out. The lid still swings open, which is the " +
                 "acknowledgement; loose debris around the hopper just reads as mess.\n\n" +
                 "Turn ON if you'd rather watch it physically pour into the truck.")]
        [SerializeField] private bool spillOnEmptied = false;

        [Header("Tipping")]
        [Tooltip("Impulse applied along the bin's mouth direction when tipped. " +
                 "Default 0.7.\n\n" +
                 "Enough to make the rubbish spill rather than drop straight down. " +
                 "Higher throws it clear of the hopper, which looks wrong.")]
        [SerializeField] private float releaseImpulse = 0.7f;

        [Tooltip("Random spread added to each piece's impulse. Default 0.35.\n\n" +
                 "Without it every piece follows an identical path and the spill reads as " +
                 "a single object rather than loose rubbish.")]
        [SerializeField] private float releaseSpread = 0.35f;

        [Tooltip("Random tumble on release. Default 0.05.\n\n" +
                 "Small values only - these are light bodies, and too much spin sends " +
                 "them pinwheeling out of the hopper.")]
        [SerializeField] private float releaseTorque = 0.05f;

        [Tooltip("Seconds spread across the pieces leaving. Default 0.25.\n\n" +
                 "Releasing all at once looks like a solid block falling out. Staggering " +
                 "makes it pour.")]
        [SerializeField] private float releaseStagger = 0.25f;

        [Header("How long spilled trash lasts")]
        [Tooltip("Seconds spilled rubbish lies around before it starts vanishing. " +
                 "Default 8.\n\n" +
                 "This is the mess-persistence dial - the whole reason a bad throw feels " +
                 "like it cost you something.\n" +
                 "  2  = tidies itself almost immediately, barely a consequence\n" +
                 "  8  = you drive past your own mess for a while  <- default\n" +
                 "  30 = the street stays visibly wrecked for most of the route\n\n" +
                 "Pieces sleep once settled, so a longer life costs almost nothing until " +
                 "you get into the hundreds.")]
        [SerializeField] private float despawnDelay = 8f;

        [Tooltip("Seconds each piece spends shrinking away. Default 0.6.\n\n" +
                 "Shrinking rather than blinking out - rubbish that pops out of existence " +
                 "reads as a bug. Raise for a gentler fade, lower for a brisker cleanup.")]
        [SerializeField] private float despawnFade = 0.6f;

        [Tooltip("Spilled rubbish never disappears. Default OFF.\n\n" +
                 "The street stays as messy as you left it for the whole session. " +
                 "Settled pieces sleep so the cost is small, but 8 bins x 12 pieces is " +
                 "96 bodies if you knock everything over.\n\n" +
                 "Useful for judging how much mess actually accumulates before deciding " +
                 "whether cleaning it up should be a mechanic.")]
        [SerializeField] private bool keepTrashForever;

        [Header("Debug")]
        [Tooltip("Material for the generated pieces. Leave empty to inherit the bin's " +
                 "contents material.")]
        [SerializeField] private Material pieceMaterial;

        private TrashPiece[] _pieces;
        private float _releaseStartTime = -1f;
        private int _releasedCount;

        private void Awake()
        {
            if (bin == null) bin = GetComponentInParent<Collectable>();
            if (stowRoot == null) stowRoot = transform;

            BuildPieces();
        }

        private void OnEnable()
        {
            if (bin == null) return;
            bin.Delivered += HandleEmptied;
            bin.Restored += HandleRefilled;
            bin.Spilled += HandleKnockedOver;
        }

        private void OnDisable()
        {
            if (bin == null) return;
            bin.Delivered -= HandleEmptied;
            bin.Restored -= HandleRefilled;
            bin.Spilled -= HandleKnockedOver;
        }

        private void Start()
        {
            // Match whatever state the bin actually starts in - a bin set to Empty in the
            // inspector shouldn't be visibly full of rubbish.
            if (bin != null && bin.IsDelivered) HideAll();
        }

        private void Update()
        {
            if (_releaseStartTime < 0f) return;

            // Stagger the pour rather than dumping everything on one frame.
            float elapsed = Time.time - _releaseStartTime;
            float perPiece = _pieces.Length > 1 ? releaseStagger / _pieces.Length : 0f;

            while (_releasedCount < _pieces.Length &&
                   (perPiece <= 0f || elapsed >= _releasedCount * perPiece))
            {
                ReleasePiece(_pieces[_releasedCount]);
                _releasedCount++;
            }

            if (_releasedCount >= _pieces.Length) _releaseStartTime = -1f;
        }

        private void BuildPieces()
        {
            _pieces = new TrashPiece[pieceCount];

            // Interior of the bin, in bin-local space. Kept inside the walls so nothing
            // pokes through while stowed.
            var extents = new Vector3(0.19f, 0.22f, 0.22f);

            for (int i = 0; i < pieceCount; i++)
            {
                GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name = $"Trash_{i + 1:00}";
                piece.transform.SetParent(stowRoot, false);

                piece.transform.localPosition = new Vector3(
                    UnityEngine.Random.Range(-extents.x, extents.x),
                    UnityEngine.Random.Range(-extents.y, extents.y),
                    UnityEngine.Random.Range(-extents.z, extents.z));

                piece.transform.localRotation = UnityEngine.Random.rotation;

                float size = UnityEngine.Random.Range(minPieceSize, maxPieceSize);
                piece.transform.localScale = new Vector3(
                    size, size * UnityEngine.Random.Range(0.6f, 1.1f), size);

                var renderer = piece.GetComponent<Renderer>();
                if (renderer != null)
                {
                    if (pieceMaterial != null) renderer.sharedMaterial = pieceMaterial;

                    // Rubbish inside a bin can't cast anything meaningful, and 96 shadow
                    // casters for objects nobody sees is pure waste.
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }

                var body = piece.AddComponent<Rigidbody>();
                body.mass = pieceMass;

                TrashPiece trash = piece.AddComponent<TrashPiece>();

                // Pushed down here because the pieces are generated at runtime - their
                // own inspector fields can never be reached by hand.
                trash.Configure(despawnDelay, despawnFade, keepTrashForever);

                _pieces[i] = trash;
            }
        }

        private void HandleEmptied(Collectable _)
        {
            if (spillOnEmptied) BeginSpill();
        }

        private void HandleKnockedOver(Collectable _)
        {
            if (spillOnKnockOver) BeginSpill();
        }

        /// <summary>
        /// Starts the pour. Safe to call again on a bin that's already spilled - the
        /// release loop simply finds nothing stowed left to throw.
        /// </summary>
        private void BeginSpill()
        {
            if (_releaseStartTime >= 0f) return;   // already pouring
            if (!HasStowedPieces()) return;

            _releaseStartTime = Time.time;
            _releasedCount = 0;
        }

        private bool HasStowedPieces()
        {
            foreach (TrashPiece piece in _pieces)
            {
                if (piece != null && piece.gameObject.activeSelf && piece.IsStowed) return true;
            }

            return false;
        }

        private void HandleRefilled(Collectable _)
        {
            _releaseStartTime = -1f;
            _releasedCount = 0;

            foreach (TrashPiece piece in _pieces)
            {
                if (piece == null) continue;

                piece.transform.SetParent(stowRoot, false);
                piece.Stow();
            }
        }

        private void ReleasePiece(TrashPiece piece)
        {
            if (piece == null) return;

            // Out through the mouth: the bin's own up, tipped toward its open face.
            Vector3 direction = (transform.up * 0.6f + transform.forward * 0.5f).normalized;
            direction += UnityEngine.Random.insideUnitSphere * releaseSpread;

            piece.Release(direction.normalized * releaseImpulse, releaseTorque);
        }

        private void HideAll()
        {
            foreach (TrashPiece piece in _pieces)
            {
                if (piece != null) piece.gameObject.SetActive(false);
            }
        }
    }
}
