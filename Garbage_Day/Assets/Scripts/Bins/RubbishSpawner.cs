using UnityEngine;
using UnityEngine.Serialization;
using GarbageDay.Collect;

namespace GarbageDay.Bins
{
    /// <summary>
    /// The loose rubbish inside a bin or a bag: spawns it, keeps it stowed, and tips it out
    /// when the container is emptied or split open.
    ///
    /// Driven entirely by Collectable's Delivered, Restored and Spilled events, so the container
    /// itself needs no knowledge of trash. Emptying at the truck, emptying via the debug
    /// zone, and a networked empty at Stage 13 all trigger this the same way, because they
    /// all go through TryEmpty.
    /// </summary>
    public class RubbishSpawner : MonoBehaviour
    {
        [Header("Setup")]
        [Tooltip("What this rubbish lives inside. Auto-assigned to the bin or bag on " +
                 "this object or its parents.\n\n" +
                 "Typed as Collectable rather than GarbageBin, so the same component " +
                 "fills a trash bag as well. It listens for Spilled and Delivered, and " +
                 "neither of those cares what it's inside.")]
        // FormerlySerializedAs, not a bare rename. Without it every prefab and scene
        // object silently loses this assignment - Unity matches serialized data by
        // FIELD NAME, so a rename reads as 'old field deleted, new field added'.
        [FormerlySerializedAs("bin")]
        [SerializeField] private Collectable owner;

        [Tooltip("Empty transform the pieces are parked under while stowed. Auto-assigned " +
                 "to the TrashHolder child.")]
        [FormerlySerializedAs("stowRoot")]
        [SerializeField] private Transform spawnRoot;

        [Tooltip("Pieces created at startup. Default 12.\n\n" +
                 "Only ever active for the couple of seconds between tipping and " +
                 "despawning, so this is a visual-density dial, not a performance one. " +
                 "12 pieces across 8 bins is 96 objects total and at most ~12 simulating " +
                 "at once.\n\n" +
                 "Past about 30 a single tip starts to look like a landslide.")]
        [Range(0, 40)]
        [SerializeField] private int pieceCount = 12;

        [Header("Where it sits inside")]
        [Tooltip("How much of the container's interior the rubbish fills, 0 to 1. " +
                 "Default 0.5.\n\n" +
                 "Measured from the bin or bag's own collider, so re-modelling the " +
                 "container moves the rubbish with it - no numbers to chase.\n\n" +
                 "  0.3 = a tight clump at the centre, never visible\n" +
                 "  0.5 = comfortably inside  <- default\n" +
                 "  0.9 = pressed against the walls; pokes through anything rounded, " +
                 "because a collider is a box and a bag is not.\n\n" +
                 "Pieces are placed in an ELLIPSOID rather than a box, and each is inset " +
                 "by its own corner-to-centre radius, so a long piece can't stick out " +
                 "however it's rotated.")]
        [Range(0.1f, 1f)]
        [SerializeField] private float fillFraction = 0.5f;

        [Tooltip("Use these half-sizes instead of measuring the container. Leave at zero " +
                 "to measure.\n\n" +
                 "Only needed when the collider is a poor guide to the inside - a very " +
                 "irregular model, or a container whose collider deliberately extends past " +
                 "its shell.")]
        [SerializeField] private Vector3 interiorOverride = Vector3.zero;

        [Header("Piece shape")]
        [Tooltip("The rubbish prefabs to spawn. THIS is how you control what the rubbish " +
                 "looks like.\n\n" +
                 "Setup step 21 fills this with a starter set in Assets/Prefabs/Trash. " +
                 "Add a shape by dragging another prefab in; remove one by shrinking the " +
                 "list. Each piece picks at random, so the mix here is the mix you see.\n\n" +
                 "A prefab needs a mesh and a CONVEX collider, nothing else - the " +
                 "rigidbody and despawn behaviour are added at spawn.\n\n" +
                 "Leave EMPTY to fall back to the generated primitives below.")]
        [SerializeField] private GameObject[] piecePrefabs;

        [Tooltip("Shapes generated when Piece Prefabs is empty. Default Box, Flat, Sphere.\n\n" +
                 "The no-art fallback, so a fresh scene still has varied rubbish. Prefabs " +
                 "beat this whenever any are assigned.\n\n" +
                 "Watch the colliders: Box and Flat get a BoxCollider that squashes " +
                 "correctly, but Sphere and Capsule take their radius from the largest " +
                 "axis - a flattened sphere still rolls like a ball.")]
        [SerializeField] private TrashShape[] shapes = { TrashShape.Box, TrashShape.Flat, TrashShape.Sphere };

        [Tooltip("Random size multiplier applied to PREFAB pieces. Default 0.85 to 1.15.\n\n" +
                 "Multiplied against the prefab's own scale, never replacing it - the " +
                 "proportions you modelled are yours, this only varies how big each one " +
                 "comes out.\n\n" +
                 "Set both to 1 for identical sizes.")]
        [SerializeField] private Vector2 prefabScaleRange = new Vector2(0.85f, 1.15f);

        [Tooltip("Use Piece Material on prefab pieces too. Default OFF.\n\n" +
                 "Off because a prefab's own materials are usually the entire reason you " +
                 "supplied a prefab. Turn ON to force everything to one colour.")]
        [SerializeField] private bool overridePrefabMaterial;

        [Tooltip("Smallest generated piece edge length, in metres. Default 0.09. " +
                 "Primitives only - prefabs use Prefab Scale Range instead.")]
        [SerializeField] private float minPieceSize = 0.09f;

        [Tooltip("Largest piece edge length, in metres. Default 0.17.\n\n" +
                 "Must stay well under the container's internal width (0.58) or pieces visibly " +
                 "poke through the sides while stowed.")]
        [SerializeField] private float maxPieceSize = 0.17f;

        [Tooltip("Mass of each piece, in kg. Default 0.6.\n\n" +
                 "Deliberately light. Heavy debris bouncing around the hopper shoves the " +
                 "truck, and a 3.5-tonne truck being nudged by litter looks broken.")]
        [SerializeField] private float pieceMass = 0.6f;

        [Tooltip("How much a generated Box or Sphere is squashed on its Y axis. " +
                 "Default 0.55 to 1.1.\n\n" +
                 "Stops every generated piece being a perfect cube or ball. Was hardcoded " +
                 "at 0.6-1.1 before shapes existed.\n\n" +
                 "Ignored by Flat, which uses Flat Thickness, and by Capsule and Cylinder, " +
                 "which are already elongated.")]
        [SerializeField] private Vector2 squashRange = new Vector2(0.55f, 1.1f);

        [Tooltip("Thickness of Flat pieces, as a fraction of their width. Default 0.28.\n\n" +
                 "Flattened cardboard and packets. Below about 0.1 pieces get thin enough " +
                 "to visibly intersect each other when several land in a pile.")]
        [Range(0.05f, 1f)]
        [SerializeField] private float flatThickness = 0.28f;

        [Header("When it spills")]
        [Tooltip("Spill when the container is knocked over or burst. Default ON.\n\n" +
                 "This is the main one: throw a bin badly, land a bag hard, clip either with " +
                 "drop it down a kerb, and it dumps its load on the street.\n\n" +
                 "Note spilling does NOT collect it for route purposes - you've made a " +
                 "mess, not done the job. It still has to reach the truck.")]
        [SerializeField] private bool spillOnKnockOver = true;

        [Tooltip("Also spill loose rubbish when tipped into the truck hopper. Default OFF.\n\n" +
                 "Off because the truck is where rubbish is supposed to go - it doesn't " +
                 "need to be seen tumbling out. The lid still swings open, which is the " +
                 "acknowledgement; loose debris around the hopper just reads as mess.\n\n" +
                 "Turn ON if you'd rather watch it physically pour into the truck.")]
        [SerializeField] private bool spillOnEmptied = false;

        [Header("Tipping")]
        [Tooltip("Impulse applied along the container's mouth direction when tipped. " +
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

        [Header("Reloading")]
        [Tooltip("Put rubbish back inside after it has vanished, so this can spill again. " +
                 "Default ON.\n\n" +
                 "Without it a bin or bag spills exactly once per session and every throw " +
                 "after that is silent - the pieces have all been used up.\n\n" +
                 "Only reloads while the thing still counts as uncollected, so an emptied " +
                 "bin stays empty however often you knock it over.\n\n" +
                 "Turn OFF for one spill per route, which makes the first mess feel " +
                 "final.")]
        [SerializeField] private bool reloadAfterSpill = true;

        [Tooltip("Seconds between reload checks. Default 0.5.\n\n" +
                 "Not a delay before reloading - a piece goes back the first check AFTER " +
                 "it has vanished from the street. So the real wait is the despawn timing " +
                 "above, and this just decides how often that's noticed.\n\n" +
                 "There's no reason to test six inactive objects every frame.")]
        [SerializeField] private float reloadCheckInterval = 0.5f;

        [Header("Debug")]
        [Tooltip("Material for the generated pieces. Leave empty to inherit the container's " +
                 "contents material.")]
        [SerializeField] private Material pieceMaterial;

        private TrashPiece[] _pieces;

        // Where each piece sat inside the container when it was built. Captured because
        // Release unparents with worldPositionStays: true, which turns the piece's LOCAL
        // position into a world one - re-parenting later without these would drop it back
        // at a world coordinate expressed as a local offset, i.e. streets away.
        private Vector3[] _stowPositions;
        private Quaternion[] _stowRotations;

        private float _releaseStartTime = -1f;
        private int _releasedCount;
        private float _nextReloadCheck;

        private void Awake()
        {
            if (owner == null) owner = GetComponentInParent<Collectable>();
            if (spawnRoot == null) spawnRoot = transform;

            BuildPieces();
        }

        private void OnEnable()
        {
            if (owner == null) return;
            owner.Delivered += HandleEmptied;
            owner.Restored += HandleRefilled;
            owner.Spilled += HandleKnockedOver;
        }

        private void OnDisable()
        {
            if (owner == null) return;
            owner.Delivered -= HandleEmptied;
            owner.Restored -= HandleRefilled;
            owner.Spilled -= HandleKnockedOver;
        }

        private void Start()
        {
            // Match whatever state the container actually starts in - a bin set to Empty in the
            // inspector shouldn't be visibly full of rubbish.
            if (owner != null && owner.IsDelivered) HideAll();
        }

        private void Update()
        {
            UpdatePour();
            UpdateReload();
        }

        private void UpdatePour()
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

        /// <summary>
        /// Collects pieces that have finished despawning and puts them back inside.
        ///
        /// A piece is only taken back once it has DEACTIVATED itself - one still lying in
        /// the street is left alone, because teleporting visible rubbish back into a bin
        /// reads as a glitch rather than as a reload.
        /// </summary>
        private void UpdateReload()
        {
            if (!reloadAfterSpill) return;
            if (_releaseStartTime >= 0f) return;          // still pouring
            if (Time.time < _nextReloadCheck) return;

            _nextReloadCheck = Time.time + Mathf.Max(0.05f, reloadCheckInterval);

            // An emptied bin has nothing left to spill, whatever you do to it. A collected
            // bag is gone. Either way, refilling would be inventing rubbish.
            if (owner != null && owner.IsDelivered) return;

            int reloaded = 0;

            for (int i = 0; i < _pieces.Length; i++)
            {
                TrashPiece piece = _pieces[i];
                if (piece == null) continue;

                // Active means it's still out there, either lying about or mid-fade.
                if (piece.gameObject.activeSelf) continue;

                StowPiece(i);
                reloaded++;
            }

            if (reloaded > 0 && owner != null) owner.NotifyReloaded();
        }

        private void BuildPieces()
        {
            _pieces = new TrashPiece[pieceCount];
            _stowPositions = new Vector3[pieceCount];
            _stowRotations = new Quaternion[pieceCount];

            ResolveInterior(out Vector3 centre, out Vector3 extents);

            for (int i = 0; i < pieceCount; i++)
            {
                GameObject piece = CreatePiece(out bool fromPrefab, out TrashShape shape);

                piece.name = $"Trash_{i + 1:00}";
                piece.transform.SetParent(spawnRoot, false);

                // Scaled BEFORE it's positioned, because where a piece can safely sit
                // depends on how big it ended up.
                ApplyScale(piece.transform, fromPrefab, shape);

                piece.transform.localRotation = UnityEngine.Random.rotation;
                piece.transform.localPosition = PlaceInside(piece, centre, extents);

                ApplyLook(piece, fromPrefab);

                // A supplied prefab may already carry these. Reusing rather than adding
                // avoids a second rigidbody, which Unity accepts and then behaves oddly with.
                var body = piece.GetComponent<Rigidbody>();
                if (body == null) body = piece.AddComponent<Rigidbody>();
                body.mass = pieceMass;

                TrashPiece trash = piece.GetComponent<TrashPiece>();
                if (trash == null) trash = piece.AddComponent<TrashPiece>();

                // Pushed down here because the pieces are spawned at runtime - their own
                // inspector fields can never be reached by hand. Configure also re-reads
                // the scale, which is why it must come after ApplyScale.
                trash.Configure(despawnDelay, despawnFade, keepTrashForever);

                _pieces[i] = trash;
                _stowPositions[i] = piece.transform.localPosition;
                _stowRotations[i] = piece.transform.localRotation;
            }
        }

        /// <summary>
        /// The usable space inside this container, in the spawn root's local space.
        ///
        /// Measured from the owner's own collider rather than hardcoded, because the old
        /// numbers were tuned for a wheelie bin and every bag inherited them - which is
        /// exactly why rubbish poked out of bags. Re-model the container, refit its
        /// collider, and the rubbish follows.
        /// </summary>
        private void ResolveInterior(out Vector3 centre, out Vector3 extents)
        {
            centre = Vector3.zero;

            if (interiorOverride.sqrMagnitude > 0f)
            {
                extents = interiorOverride;
                return;
            }

            var box = owner != null ? owner.BodyCollider as BoxCollider : null;

            if (box == null)
            {
                // No box to measure - fall back to the old wheelie-bin interior.
                extents = new Vector3(0.19f, 0.22f, 0.22f);
                return;
            }

            extents = box.size * 0.5f * fillFraction;

            // The spawn root usually sits a little off the collider's middle, so centre
            // the rubbish on the container rather than on this transform.
            centre = spawnRoot.InverseTransformPoint(box.transform.TransformPoint(box.center));
        }

        /// <summary>
        /// A spot inside the container that this piece fits in whatever way it's turned.
        ///
        /// An ellipsoid, not a box: a box distribution puts pieces in the corners, and the
        /// corners of a collider around a rounded bag are outside the bag. Each piece is
        /// then inset by its own corner-to-centre radius, which is the only measure that
        /// holds under the random rotation applied above.
        /// </summary>
        private Vector3 PlaceInside(GameObject piece, Vector3 centre, Vector3 extents)
        {
            float radius = PieceRadius(piece);

            Vector3 usable = new Vector3(
                Mathf.Max(0f, extents.x - radius),
                Mathf.Max(0f, extents.y - radius),
                Mathf.Max(0f, extents.z - radius));

            return centre + Vector3.Scale(UnityEngine.Random.insideUnitSphere, usable);
        }

        /// <summary>
        /// The radius of the sphere this piece fits in, at its final scale.
        ///
        /// Corner distance rather than half-width, because the piece gets a random
        /// rotation - half-width would be right only for the one orientation nobody gets.
        /// </summary>
        private static float PieceRadius(GameObject piece)
        {
            float radius = 0f;

            foreach (MeshFilter filter in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;

                Vector3 extents = Vector3.Scale(filter.sharedMesh.bounds.extents,
                                                filter.transform.lossyScale);

                radius = Mathf.Max(radius, extents.magnitude);
            }

            return radius;
        }

        /// <summary>
        /// Puts one piece back where it started, inside the container.
        ///
        /// The stored local transform matters: Release unparented it with
        /// worldPositionStays: true, so its localPosition is now a world coordinate.
        /// Re-parenting alone would leave it sitting that far from the bin.
        /// </summary>
        private void StowPiece(int index)
        {
            TrashPiece piece = _pieces[index];
            if (piece == null) return;

            piece.transform.SetParent(spawnRoot, false);
            piece.transform.localPosition = _stowPositions[index];
            piece.transform.localRotation = _stowRotations[index];

            piece.Stow();
        }

        /// <summary>
        /// One piece of rubbish: a prefab if any are assigned, otherwise a primitive.
        ///
        /// Prefabs win whenever the list has anything in it. That ordering is the whole
        /// point - the generated shapes exist so a scene with no art still looks like
        /// rubbish, not as something you have to opt out of later.
        /// </summary>
        private GameObject CreatePiece(out bool fromPrefab, out TrashShape shape)
        {
            shape = TrashShape.Box;

            GameObject prefab = PickPrefab();
            if (prefab != null)
            {
                fromPrefab = true;
                return Instantiate(prefab);
            }

            fromPrefab = false;
            shape = PickShape();

            return GameObject.CreatePrimitive(ToPrimitive(shape));
        }

        private GameObject PickPrefab()
        {
            if (piecePrefabs == null || piecePrefabs.Length == 0) return null;

            // Chosen per piece, so one container holds a mix rather than eight of one thing.
            GameObject chosen = piecePrefabs[UnityEngine.Random.Range(0, piecePrefabs.Length)];

            // A gap in the list is a half-finished edit, not a request for a primitive -
            // say so rather than silently substituting a cube.
            if (chosen == null)
                Debug.LogWarning($"[RubbishSpawner] '{name}' has an empty slot in Piece " +
                                 "Prefabs. Falling back to a generated shape.", this);

            return chosen;
        }

        private TrashShape PickShape()
        {
            if (shapes == null || shapes.Length == 0) return TrashShape.Box;
            return shapes[UnityEngine.Random.Range(0, shapes.Length)];
        }

        private static PrimitiveType ToPrimitive(TrashShape shape)
        {
            switch (shape)
            {
                case TrashShape.Sphere:   return PrimitiveType.Sphere;
                case TrashShape.Capsule:  return PrimitiveType.Capsule;
                case TrashShape.Cylinder: return PrimitiveType.Cylinder;

                // Box and Flat are both cubes - they differ only in how they're scaled.
                default:                  return PrimitiveType.Cube;
            }
        }

        private void ApplyScale(Transform piece, bool fromPrefab, TrashShape shape)
        {
            if (fromPrefab)
            {
                // Multiplied, never overwritten. The prefab's proportions are a decision
                // someone made; this only varies how big each copy comes out.
                piece.localScale *= UnityEngine.Random.Range(prefabScaleRange.x, prefabScaleRange.y);
                return;
            }

            float size = UnityEngine.Random.Range(minPieceSize, maxPieceSize);
            piece.localScale = new Vector3(size, size * HeightFactorFor(shape), size);
        }

        private float HeightFactorFor(TrashShape shape)
        {
            switch (shape)
            {
                case TrashShape.Flat:
                    return flatThickness;

                // Unity's capsule and cylinder are 2 units tall against 1 wide, so a
                // uniform scale makes them twice the length of a box of the same size.
                // Trimmed so a bottle reads as a bottle rather than a fence post.
                case TrashShape.Capsule:
                case TrashShape.Cylinder:
                    return 0.6f;

                default:
                    return UnityEngine.Random.Range(squashRange.x, squashRange.y);
            }
        }

        private void ApplyLook(GameObject piece, bool fromPrefab)
        {
            foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;

                // A prefab's own materials are usually why you supplied a prefab, so they
                // survive unless you deliberately ask for the override.
                if (pieceMaterial != null && (!fromPrefab || overridePrefabMaterial))
                    renderer.sharedMaterial = pieceMaterial;

                // Rubbish inside a closed container can't cast anything meaningful, and 96 shadow
                // casters for objects nobody sees is pure waste.
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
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
        /// Starts the pour. Safe to call again on something that's already spilled - the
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

            for (int i = 0; i < _pieces.Length; i++) StowPiece(i);
        }

        private void ReleasePiece(TrashPiece piece)
        {
            if (piece == null) return;

            // Out through the mouth: the container's own up, tipped toward its open face.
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
