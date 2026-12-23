namespace ScalerCore.Handlers.EnemyVisuals
{
    /// <summary>
    /// Default visual scaling: the mesh, the throwable head when there is one, and grounding
    /// so the mesh stands where the body does. Used for all enemies without an override.
    /// </summary>
    internal class DefaultVisualHandler : IEnemyVisualHandler
    {
        public object? Setup(ScaleController ctrl, EnemyHandler.State state, EnemyParent ep) => new VisualGrounding();

        public void OnLateUpdate(ScaleController ctrl, EnemyHandler.State state, object? visualState, float ratio)
        {
            VisualGrounding.ScaleMesh(ctrl, state, ratio);
            if (state.BtHead != null)
                state.BtHead.transform.localScale = state.BtHeadOriginalScale * ratio;

            (visualState as VisualGrounding)?.Apply(ctrl, state, ratio);
        }

        public void OnRestore(ScaleController ctrl, EnemyHandler.State state, object? visualState)
        {
            // Hand the height back rather than snapping to the pose captured at spawn: for
            // every enemy whose mesh transform the game drives per frame, that snapshot is
            // stale the moment the enemy walks anywhere.
            (visualState as VisualGrounding)?.Restore(state.AnimTarget);

            if (state.AnimTarget != null)
                state.AnimTarget.localScale = state.AnimOriginalScale;
            if (state.BtHead != null)
                state.BtHead.transform.localScale = state.BtHeadOriginalScale;
        }
    }
}
