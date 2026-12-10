using System;
using System.Collections.Generic;

namespace SofiasAISuite.Core.Synergy
{
    public sealed class SquadThreat
    {
        public string Id { get; set; } = string.Empty;
        public float Priority { get; set; }
    }

    public sealed class SquadBlackboard
    {
        public string? FocusTargetId { get; private set; }
        public int VeilDegradation { get; private set; }
        public string? KillBoxTargetId { get; private set; }
        public string? KillBoxShooterId { get; private set; }
        public int KillBoxX { get; private set; }
        public int KillBoxY { get; private set; }
        private readonly HashSet<string> _remainingActors = new HashSet<string>();

        public void SetRemainingActors(IEnumerable<string> actorIds)
        {
            if (actorIds == null) throw new ArgumentNullException(nameof(actorIds));
            _remainingActors.Clear();
            foreach (string id in actorIds)
                if (!string.IsNullOrEmpty(id)) _remainingActors.Add(id);
        }

        public bool HasRemainingTurn(string actorId) => _remainingActors.Contains(actorId);

        public void SetKillBox(string shooterId, string targetId, int x, int y)
        {
            if (string.IsNullOrEmpty(shooterId)) throw new ArgumentException("A shooter ID is required.", nameof(shooterId));
            if (string.IsNullOrEmpty(targetId)) throw new ArgumentException("A target ID is required.", nameof(targetId));
            KillBoxShooterId = shooterId;
            KillBoxTargetId = targetId;
            KillBoxX = x;
            KillBoxY = y;
        }

        public void SetVeilDegradation(int value)
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            VeilDegradation = value;
        }

        public void Refresh(IEnumerable<SquadThreat> threats)
        {
            if (threats == null) throw new ArgumentNullException(nameof(threats));

            string? bestId = null;
            float bestPriority = float.NegativeInfinity;
            foreach (SquadThreat threat in threats)
            {
                if (threat == null || string.IsNullOrEmpty(threat.Id) || float.IsNaN(threat.Priority))
                    continue;

                if (threat.Priority > bestPriority
                    || (threat.Priority == bestPriority && threat.Id == FocusTargetId))
                {
                    bestPriority = threat.Priority;
                    bestId = threat.Id;
                }
            }

            FocusTargetId = bestId;
        }

        public void Clear()
        {
            FocusTargetId = null;
            VeilDegradation = 0;
            KillBoxShooterId = null;
            KillBoxTargetId = null;
            KillBoxX = 0;
            KillBoxY = 0;
            _remainingActors.Clear();
        }
    }

    public static class SquadSynergyCoordinator
    {
        public static float ExtraTurnValue(float estimatedDamage, bool isMainCharacter, bool soloMode, float spotlightBonus)
        {
            float damage = float.IsNaN(estimatedDamage) ? 0f : Math.Max(0f, estimatedDamage);
            float bonus = float.IsNaN(spotlightBonus) ? 0f : Math.Max(0f, spotlightBonus);
            return damage + (soloMode && isMainCharacter && damage > 0f ? bonus : 0f);
        }

        public static float FocusBonus(SquadBlackboard blackboard, string targetId, float strength)
        {
            if (blackboard == null) throw new ArgumentNullException(nameof(blackboard));
            if (float.IsNaN(strength) || strength <= 0f || string.IsNullOrEmpty(targetId)
                || targetId != blackboard.FocusTargetId)
                return 0f;

            return 16f * Math.Min(strength, 2f);
        }
    }
}
