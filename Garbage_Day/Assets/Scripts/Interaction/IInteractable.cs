namespace GarbageDay.Interaction
{
    /// <summary>
    /// Implemented by anything the player can interact with: bins, the driver seat,
    /// the truck's rear collection point, doors, whatever comes later.
    ///
    /// This is the one contract the whole game's interaction goes through. Keep it small.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>
        /// The verb shown in the on-screen prompt - "Grab", "Drive", "Exit", "Empty".
        /// The UI supplies the key, so return only the verb.
        ///
        /// This is a property rather than a fixed string because it changes with state:
        /// the driver seat says "Drive" when empty and "Exit" when you're sitting in it.
        /// </summary>
        string InteractionPrompt { get; }

        /// <summary>
        /// Whether this can be interacted with right now. Returning false hides the
        /// prompt entirely, so use it for "already empty", "someone else is driving",
        /// "hands full" - anything that should read as not-available rather than broken.
        /// </summary>
        bool CanInteract(PlayerInteractor interactor);

        /// <summary>
        /// Do the thing. Only ever called when CanInteract returned true.
        /// The interactor is passed so the object knows *who* did it, which matters
        /// once bins attach to a specific player and the truck has a specific driver.
        /// </summary>
        void Interact(PlayerInteractor interactor);
    }
}
