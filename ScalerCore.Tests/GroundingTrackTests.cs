using ScalerCore.Handlers.EnemyVisuals;
using Xunit;

namespace ScalerCore.Tests
{
    // Covers the "shrunken enemies float" report. Up to 1.0.4 the grounding nudge was written
    // as spawnLocalY + pivotToFeet * (ratio - 1), an absolute height taken once when the
    // controller registered the enemy. That is correct only for a mesh nothing else ever
    // moves. Every enemy whose mesh transform the game rewrites per frame (the NavMeshAgent
    // owns whichever transform it sits on, Enemy.Update interpolates the whole enemy toward
    // the host's position on remote clients, EnemyBowtieAnim and EnemyValuableThrowerAnim
    // copy followTarget.position onto their own transform) got pinned at its spawn height and
    // floated the moment it reached a floor at a different level. WalksToANewFloorHeight is
    // the regression: it fails against the old formula and passes against GroundingTrack.
    public class GroundingTrackTests
    {
        const float PivotToFeet = 0.9f;
        const float Shrunk = 0.4f;

        // What the nudge is worth: the feet have to come down by this much for a shrunken
        // mesh, because scaling toward a pivot above them lifted them by the same amount.
        static float Nudge(float ratio) => PivotToFeet * (ratio - 1f);

        static float Next(ref GroundingTrack track, float current, float ratio)
        {
            track.Rest(current);
            return track.Put(Nudge(ratio));
        }

        // Numbers off the running game: Thin Man, body 0.80 over the floor with the mesh pivot
        // on it. Shrunk to 0.4 the body settles at 0.32 and brings the mesh along, so there is
        // nothing left to correct. 1.1.1 took another half meter off and buried him.
        [Fact]
        public void AMeshThatRodeTheBodyDownIsLeftAlone() =>
            Assert.Equal(0f, GroundingTrack.Lift(0.8f, 0.8f, 0f, 0.4f, 0.4f), 5);

        // A boss body stays door height while the mesh grows, so all of it is ours to lift.
        [Fact]
        public void ACappedBodyLeavesTheWholeLiftToUs() =>
            Assert.Equal(0.32f, GroundingTrack.Lift(0.8f, 0.8f, 0f, 1.4f, 1f), 5);

        [Fact]
        public void AHalfCappedBodyLeavesTheRest() =>
            Assert.Equal(0.48f, GroundingTrack.Lift(0.8f, 0.8f, 0f, 2f, 1.4f), 5);

        // Pivot on the floor already, held there by the nav agent and not by the body.
        [Theory]
        [InlineData(0.4f, 0.4f)]
        [InlineData(2f, 1.4f)]
        [InlineData(1.4f, 1f)]
        public void AMeshPinnedToTheFloorStaysThere(float ratio, float bodyScale) =>
            Assert.Equal(0f, GroundingTrack.Lift(0f, 0.8f, -0.8f * bodyScale, ratio, bodyScale), 5);

        [Fact]
        public void RewritingOurOwnValueIsStable()
        {
            var track = new GroundingTrack();
            const float restingY = 2f;

            float y = Next(ref track, restingY, Shrunk);
            Assert.Equal(restingY + Nudge(Shrunk), y, 5);

            // A mesh nobody else touches reads back exactly what we wrote, so the next
            // hundred frames have to land on the same height instead of walking downward.
            for (int frame = 0; frame < 100; frame++)
                y = Next(ref track, y, Shrunk);

            Assert.Equal(restingY + Nudge(Shrunk), y, 5);
        }

        [Fact]
        public void WalksToANewFloorHeight()
        {
            var track = new GroundingTrack();
            float y = Next(ref track, 2f, Shrunk);

            // The enemy takes the stairs: something else writes the mesh height every frame,
            // and each of those heights is the pose the mesh is supposed to hold.
            float[] floors = { 2.25f, 2.5f, 2.75f, 3f, 5.5f, 1.25f };
            foreach (float floorY in floors)
            {
                y = Next(ref track, floorY, Shrunk);
                Assert.Equal(floorY + Nudge(Shrunk), y, 5);
            }
        }

        [Fact]
        public void TransitionKeepsUpWithAChangingRatio()
        {
            var track = new GroundingTrack();
            const float restingY = 1.5f;
            float y = restingY;

            // Shrink animation: the ratio moves every frame while the mesh stays put, so the
            // nudge has to be re-derived from the same resting height, not compounded.
            foreach (float ratio in new[] { 1f, 0.85f, 0.7f, 0.55f, Shrunk })
            {
                y = Next(ref track, y, ratio);
                Assert.Equal(restingY + Nudge(ratio), y, 5);
            }
        }

        [Fact]
        public void ReleaseHandsBackTheHeightTheGameHad()
        {
            var track = new GroundingTrack();
            const float restingY = 2f;
            float y = Next(ref track, restingY, Shrunk);

            Assert.True(track.TryRelease(y, out float restored));
            Assert.Equal(restingY, restored, 5);
        }

        [Fact]
        public void ReleaseLeavesAHeightSomebodyElseWrote()
        {
            var track = new GroundingTrack();
            Next(ref track, 2f, Shrunk);

            // The game moved the mesh after our last write, so there is no nudge of ours left
            // to take out and the current height has to survive the restore untouched.
            Assert.False(track.TryRelease(7.5f, out _));
        }
    }
}
