using System;
using Kingmaker.Controllers.TurnBased;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Entities.Base;

namespace SofiasAISuite.Concurrency
{
    /// <summary>
    /// Disposable helper that temporarily points TurnController.TurnOrder's active unit to a wave member
    /// strictly for Rulebook-sensitive calls (turn start, ability cast, turn end) and restores cleanly in Dispose().
    /// </summary>
    public readonly struct CurrentUnitScope : IDisposable
    {
        private readonly TurnOrderQueue? _queue;
        private readonly EntityRef<MechanicEntity> _previousUnit;
        private readonly bool _changed;

        private CurrentUnitScope(TurnOrderQueue? queue, BaseUnitEntity? target)
        {
            _queue = queue;
            _previousUnit = default;
            _changed = false;

            if (queue != null && target != null && queue.CurrentUnit != target)
            {
                _previousUnit = queue.m_CurrentUnit;
                queue.m_CurrentUnit = target;
                _changed = true;
            }
        }

        public static CurrentUnitScope Focus(TurnController? turnController, BaseUnitEntity? unit)
        {
            return new CurrentUnitScope(turnController?.TurnOrder, unit);
        }

        public void Dispose()
        {
            if (_changed && _queue != null)
            {
                _queue.m_CurrentUnit = _previousUnit;
            }
        }
    }
}
