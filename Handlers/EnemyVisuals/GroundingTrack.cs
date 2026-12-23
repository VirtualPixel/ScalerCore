namespace ScalerCore.Handlers.EnemyVisuals
{
    /// <summary>
    /// Decides which height a scaled enemy mesh gets nudged from.
    ///
    /// The nudge is one line of arithmetic; what goes wrong is the baseline. A mesh nobody else
    /// touches keeps the height it had when the enemy was first scaled, and rewriting the same
    /// value every frame has to be a no-op. A mesh the game repositions per frame has a new
    /// resting height every frame, and using a stored one pins it where it was when it spawned. Both cases fall out of one rule: if
    /// the height is no longer the value we left there, somebody else wrote it, and theirs
    /// is the one to work from.
    ///
    /// Deliberately free of Unity types so it can be checked without a scene.
    /// </summary>
    internal struct GroundingTrack
    {
        float _restY;
        float _lastWrittenY;
        bool  _wrote;

        /// <summary>
        /// How far to move the mesh along the body's up.
        /// </summary>
        /// <param name="pivotHeight">Mesh pivot above the floor, at full size.</param>
        /// <param name="bodyHeight">Body above the floor, at full size.</param>
        /// <param name="overBody">Where the game has the pivot right now, above the body.</param>
        internal static float Lift(float pivotHeight, float bodyHeight, float overBody, float ratio, float bodyScale) =>
            pivotHeight * ratio - (bodyHeight * bodyScale + overBody);

        /// <summary>The height the game wants, with our own nudge taken out if it is still in.</summary>
        internal float Rest(float current)
        {
            // Transform writes round-trip exactly, so an exact comparison is the question
            // being asked: is this still our value, or did something else move the mesh?
            if (!_wrote || current != _lastWrittenY)
                _restY = current;
            return _restY;
        }

        /// <summary>Nudge from the height Rest just handed out.</summary>
        internal float Put(float nudge)
        {
            _lastWrittenY = _restY + nudge;
            _wrote = true;
            return _lastWrittenY;
        }

        /// <summary>
        /// The height to hand back on restore. False when our nudge is already gone, in which
        /// case whatever is there now belongs to the game and must be left alone.
        /// </summary>
        internal bool TryRelease(float currentY, out float restY)
        {
            restY = _restY;
            bool ours = _wrote && currentY == _lastWrittenY;
            _wrote = false;
            return ours;
        }
    }
}
