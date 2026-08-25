namespace GarbageDay.Bins
{
    /// <summary>
    /// The shapes Bin Contents can generate when you haven't given it prefabs of your own.
    ///
    /// Deliberately in its own file. An attribute placed directly above an enum is a
    /// CS0592 compile error that takes the whole assembly down with it, and putting the
    /// enum where no [Header] can ever drift on top of it removes that possibility
    /// rather than relying on nobody making the mistake twice.
    ///
    /// COLLIDERS ARE NOT ALL EQUAL HERE, and it matters once things start bouncing:
    ///   Box, Flat  - BoxCollider. Scales correctly on every axis, including squashed.
    ///   Sphere     - SphereCollider. Takes the LARGEST axis, so squashing is visual
    ///                only; a flattened sphere still rolls like a ball.
    ///   Capsule    - CapsuleCollider. Same largest-axis caveat.
    ///   Cylinder   - CapsuleCollider too. That's a Unity quirk, not a mistake here:
    ///                the cylinder primitive ships with a capsule collider, so it rolls
    ///                a little rounder than it looks.
    /// Plane and Quad are deliberately absent - they come with MeshColliders, which are
    /// non-convex and can't be used on a moving rigidbody.
    /// </summary>
    public enum TrashShape
    {
        /// <summary>A cube, randomly squashed on one axis. Boxes, cartons, packaging.</summary>
        Box,

        /// <summary>A deliberately flattened cube. Cardboard, flattened packets, paper.</summary>
        Flat,

        /// <summary>A ball. Fruit, crumpled paper, tins.</summary>
        Sphere,

        /// <summary>Elongated and rounded. Bottles.</summary>
        Capsule,

        /// <summary>Elongated with flat ends. Cans, tubes.</summary>
        Cylinder
    }
}
