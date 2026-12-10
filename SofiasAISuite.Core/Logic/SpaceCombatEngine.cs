using System;
using System.Collections.Generic;
using System.Linq;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Core.Logic
{
    public static class ShieldFacingLogic
    {
        public static ShieldQuadrant ComputeFacingQuadrant(float shipX, float shipZ, float shipHeadingDeg, float threatX, float threatZ)
        {
            double dx = threatX - shipX;
            double dz = threatZ - shipZ;
            double threatAngle = Math.Atan2(dx, dz) * (180.0 / Math.PI);
            double rel = ((threatAngle - shipHeadingDeg + 540.0) % 360.0) - 180.0;

            if (Math.Abs(rel) <= 45.0) return ShieldQuadrant.Fore;
            if (Math.Abs(rel) >= 135.0) return ShieldQuadrant.Aft;
            return rel > 0.0 ? ShieldQuadrant.Starboard : ShieldQuadrant.Port;
        }

        public static float ScoreHeading(ShipSnapshot ship, float candidateHeadingDeg, List<ShipSnapshot> enemies)
        {
            if (enemies.Count == 0) return 0f;
            float total = 0f;
            foreach (ShipSnapshot enemy in enemies)
            {
                ShieldQuadrant quad = ComputeFacingQuadrant(ship.X, ship.Z, candidateHeadingDeg, enemy.X, enemy.Z);
                int hp = ship.Shields.TryGetValue(quad, out int v) ? v : 0;
                total += hp <= 0 ? -45f : (hp / 100f) * 35f;
            }
            return total / enemies.Count;
        }
    }

    public static class OrdnanceArcLogic
    {
        public static SpaceWeaponSnapshot? PickBestWeapon(ShipSnapshot ship, int targetFacingShieldHp, bool forwardCorridorBlockedByAllyOrAsteroid)
        {
            bool shieldDown = targetFacingShieldHp <= 0;
            SpaceWeaponSnapshot? best = null;
            float bestScore = float.MinValue;

            foreach (SpaceWeaponSnapshot w in ship.Weapons.Where(w => w.IsAvailable))
            {
                if (w.IsTorpedo && forwardCorridorBlockedByAllyOrAsteroid)
                {
                    continue;
                }

                float score = 50f;
                if (!shieldDown)
                {
                    score += w.IsShieldStripper ? 40f : (w.IsTorpedo ? -25f : 5f);
                }
                else
                {
                    score += w.IsBroadside ? 50f : (w.IsTorpedo ? 45f : 20f);
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = w;
                }
            }

            return best;
        }
    }

    public static class BridgePostLogic
    {
        public static BridgePostAbilitySnapshot? PickPreMovementAbility(ShipSnapshot ship, CoreSettings settings, bool anyWeaponArcLinedUp)
        {
            if (ship.HullPercent < settings.SpaceRepairThresholdPercent)
            {
                var repair = ship.BridgeAbilities.FirstOrDefault(a => a.IsAvailable && a.IsRepair);
                if (repair != null) return repair;
            }

            if (!anyWeaponArcLinedUp)
            {
                var helm = ship.BridgeAbilities.FirstOrDefault(a => a.IsAvailable && a.IsHelmsmanBoost);
                if (helm != null) return helm;
            }

            return null;
        }
    }
}
