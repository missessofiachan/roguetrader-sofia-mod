using SofiasAISuite.Core.Synergy;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class WaveMicroOrderingTests
    {
        [Fact]
        public void SetupAndEmergencyWindowsPrecedePayoffWindowForLargeWaves()
        {
            for (int i = 0; i < 50; i++)
            {
                Assert.InRange(WaveMicroOrdering.InitialDelayMilliseconds(true, i), 0, 150);
                Assert.InRange(WaveMicroOrdering.InitialDelayMilliseconds(false, i), 250, 450);
            }
        }

        [Fact]
        public void PayoffsWaitForCompletedSetupAndEmergencyActions()
        {
            var gate = new WaveInitialOrderGate();
            gate.Register(0, expectsSetup: true);
            gate.Register(1, expectsSetup: false);

            gate.ActionCompleted(0, stage: 1);
            gate.ActionCompleted(1, stage: 1);
            Assert.True(gate.HasPending);
            Assert.True(gate.IsPending(0));
            Assert.False(gate.IsPending(1));

            gate.ActionCompleted(0, stage: 2);
            Assert.False(gate.HasPending);
        }

        [Fact]
        public void FinishedOrIncapacitatedPrimerCannotKeepWaveBlocked()
        {
            var gate = new WaveInitialOrderGate();
            gate.Register(0, expectsSetup: true);
            gate.TurnCompleted(0);
            Assert.False(gate.HasPending);
        }
    }
}
