using System;
using System.Collections.Generic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Logic
{
    public static class ControlEvaluator
    {
        public static bool ShouldAiControl(UnitSnapshot unit, CoreSettings settings, bool isPaused, bool isSpaceCombat)
        {
            if (isSpaceCombat || isPaused || !settings.GlobalAiEnabled || !unit.IsInPlayerParty || !unit.IsAlive)
            {
                return false;
            }

            switch (settings.ActiveControlMode)
            {
                case ControlMode.SoloProtagonist:
                    return !unit.IsMainCharacter;
                case ControlMode.FullAutoBattler:
                    return true;
                case ControlMode.CustomPerUnit:
                    string key = unit.IsMainCharacter ? "MAIN_CHARACTER" : unit.UniqueId;
                    return settings.GetUnitAiEnabled(key, !unit.IsMainCharacter);
                default:
                    return false;
            }
        }
    }

    public sealed class CriticalHealthPauseGuard
    {
        private bool _alreadyPausedForCriticalHealth;

        public bool ShouldPause(bool enabled, bool inGroundCombat, bool paused, bool captainAlive,
            float hpPercent, int thresholdPercent)
        {
            if (!enabled || !inGroundCombat || !captainAlive || float.IsNaN(hpPercent) || hpPercent > thresholdPercent)
            {
                _alreadyPausedForCriticalHealth = false;
                return false;
            }
            if (paused || _alreadyPausedForCriticalHealth) return false;
            _alreadyPausedForCriticalHealth = true;
            return true;
        }

        public void Reset() => _alreadyPausedForCriticalHealth = false;
    }

    public sealed class TurnWatchdogAndGuard
    {
        private readonly ITimeProvider _time;
        private readonly float _timeoutSeconds;
        private readonly int _maxActions;
        private readonly HashSet<string> _attemptedKeys = new HashSet<string>();

        private float _startTime;
        public int ActionsTaken { get; private set; }
        public bool IsTimedOut => (_time.NowSeconds - _startTime) >= _timeoutSeconds;
        public bool IsActionCapReached => ActionsTaken >= _maxActions;

        public TurnWatchdogAndGuard(ITimeProvider time, float timeoutSeconds = 8.0f, int maxActions = 15)
        {
            _time = time;
            _timeoutSeconds = timeoutSeconds;
            _maxActions = maxActions;
            _startTime = time.NowSeconds;
        }

        public bool TryRecordAction(string unitId, string abilityGuid, string targetKey)
        {
            if (IsTimedOut || IsActionCapReached)
            {
                return false;
            }

            string key = $"{unitId}::{abilityGuid}::{targetKey}";
            if (!_attemptedKeys.Add(key))
            {
                return false;
            }

            ActionsTaken++;
            return true;
        }
    }
}
