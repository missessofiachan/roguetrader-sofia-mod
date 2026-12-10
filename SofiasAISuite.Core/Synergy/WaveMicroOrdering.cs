using System;
using System.Collections.Generic;

namespace SofiasAISuite.Core.Synergy
{
    public static class WaveMicroOrdering
    {
        public static int InitialDelayMilliseconds(bool setupOrEmergency, int ordinal)
        {
            int safeOrdinal = ordinal < 0 ? 0 : ordinal;
            return setupOrEmergency
                ? (safeOrdinal % 7) * 25
                : 250 + (safeOrdinal % 9) * 25;
        }
    }

    public sealed class WaveInitialOrderGate
    {
        private readonly Dictionary<int, bool> _pending = new Dictionary<int, bool>();

        public bool HasPending => _pending.Count > 0;
        public bool IsPending(int memberId) => _pending.ContainsKey(memberId);

        public void Register(int memberId, bool expectsSetup)
        {
            if (_pending.ContainsKey(memberId))
                throw new InvalidOperationException("Wave member is already registered.");
            _pending.Add(memberId, expectsSetup);
        }

        public void ActionCompleted(int memberId, int stage)
        {
            if (_pending.TryGetValue(memberId, out bool expectsSetup) && (!expectsSetup || stage != 1))
                _pending.Remove(memberId);
        }

        public void TurnCompleted(int memberId) => _pending.Remove(memberId);
    }
}
