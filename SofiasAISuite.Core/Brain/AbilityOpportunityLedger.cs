using System;
using System.Collections.Generic;
using System.Linq;

namespace SofiasAISuite.Core.Brain
{
    public sealed class MissedAbility
    {
        public string UnitName { get; set; } = string.Empty;
        public string AbilityName { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public int RejectionCount { get; set; }
        public bool HasUnknownEffects { get; set; }
    }

    public sealed class AbilityOpportunityLedger
    {
        private sealed class Entry
        {
            public string UnitName = string.Empty;
            public string AbilityName = string.Empty;
            public bool SeenOffCooldownOrBonusUse;
            public bool ExecutionStarted;
            public bool HasUnknownEffects;
            public Dictionary<string, int> Rejections = new Dictionary<string, int>();
        }

        private readonly Dictionary<(string UnitId, string AbilityId), Entry> _entries =
            new Dictionary<(string, string), Entry>();

        public void Observe(string unitId, string unitName, string abilityId, string abilityName, bool hasUnknownEffects = false)
        {
            Entry entry = GetOrCreate(unitId, unitName, abilityId, abilityName);
            entry.SeenOffCooldownOrBonusUse = true;
            entry.HasUnknownEffects |= hasUnknownEffects;
        }

        public void MarkExecutionStarted(string unitId, string unitName, string abilityId, string abilityName)
        {
            GetOrCreate(unitId, unitName, abilityId, abilityName).ExecutionStarted = true;
        }

        public void Reject(string unitId, string unitName, string abilityId, string abilityName, string reason)
        {
            if (string.IsNullOrEmpty(reason)) throw new ArgumentException("A rejection reason is required.", nameof(reason));
            Entry entry = GetOrCreate(unitId, unitName, abilityId, abilityName);
            entry.Rejections.TryGetValue(reason, out int count);
            entry.Rejections[reason] = count + 1;
        }

        public List<MissedAbility> GetMissed()
        {
            var result = new List<MissedAbility>();
            foreach (Entry entry in _entries.Values)
            {
                if (!entry.SeenOffCooldownOrBonusUse || entry.ExecutionStarted) continue;
                var top = entry.Rejections.OrderByDescending(r => r.Value).ThenBy(r => r.Key, StringComparer.Ordinal).FirstOrDefault();
                result.Add(new MissedAbility
                {
                    UnitName = entry.UnitName,
                    AbilityName = entry.AbilityName,
                    Reason = top.Key ?? "No recorded rejection",
                    RejectionCount = top.Value,
                    HasUnknownEffects = entry.HasUnknownEffects
                });
            }
            return result.OrderBy(e => e.UnitName, StringComparer.Ordinal)
                .ThenBy(e => e.AbilityName, StringComparer.Ordinal).ToList();
        }

        public void Clear() => _entries.Clear();

        private Entry GetOrCreate(string unitId, string unitName, string abilityId, string abilityName)
        {
            if (string.IsNullOrEmpty(unitId)) throw new ArgumentException("A unit ID is required.", nameof(unitId));
            if (string.IsNullOrEmpty(abilityId)) throw new ArgumentException("An ability ID is required.", nameof(abilityId));
            var key = (unitId, abilityId);
            if (!_entries.TryGetValue(key, out Entry entry))
            {
                entry = new Entry();
                _entries.Add(key, entry);
            }
            entry.UnitName = unitName;
            entry.AbilityName = abilityName;
            return entry;
        }
    }
}
