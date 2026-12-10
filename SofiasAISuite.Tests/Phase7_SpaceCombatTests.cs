using System.Collections.Generic;
using SofiasAISuite.Core.Logic;
using SofiasAISuite.Core.Settings;
using SofiasAISuite.Core.Snapshots;
using Xunit;

namespace SofiasAISuite.Tests
{
    public class Phase7_SpaceCombatTests
    {
        [Fact]
        public void ShieldFacingEvaluator_MapsBearings_AndPrefersPresentingIntactShieldOverCollapsed()
        {
            var ship = new ShipSnapshot { X = 0f, Z = 0f };
            ship.Shields[ShieldQuadrant.Fore] = 0;       // Collapsed
            ship.Shields[ShieldQuadrant.Port] = 100;     // Intact 100%
            ship.Shields[ShieldQuadrant.Starboard] = 50;
            ship.Shields[ShieldQuadrant.Aft] = 20;

            var enemyNorth = new ShipSnapshot { X = 0f, Z = 10f }; // Bearing 0 deg (North)

            // Heading 0 deg presents Fore (0%) to North; Heading 90 deg (East) presents Port (100%) to North!
            Assert.Equal(ShieldQuadrant.Fore, ShieldFacingLogic.ComputeFacingQuadrant(0f, 0f, 0f, 0f, 10f));
            Assert.Equal(ShieldQuadrant.Port, ShieldFacingLogic.ComputeFacingQuadrant(0f, 0f, 90f, 0f, 10f));

            float scoreCollapsed = ShieldFacingLogic.ScoreHeading(ship, 0f, new List<ShipSnapshot> { enemyNorth });
            float scoreIntact = ShieldFacingLogic.ScoreHeading(ship, 90f, new List<ShipSnapshot> { enemyNorth });
            Assert.True(scoreIntact > scoreCollapsed);
        }

        [Fact]
        public void OrdnanceAndArcScorer_StripsShieldsFirst_ThenPunishesHull_AndBlocksUnsafeTorpedoes()
        {
            var ship = new ShipSnapshot();
            ship.Weapons.Add(new SpaceWeaponSnapshot { Name = "Dorsal Lance", Arc = SpaceWeaponArc.Dorsal, IsShieldStripper = true });
            ship.Weapons.Add(new SpaceWeaponSnapshot { Name = "Starboard Macro", Arc = SpaceWeaponArc.Starboard });
            ship.Weapons.Add(new SpaceWeaponSnapshot { Name = "Prow Torpedoes", Arc = SpaceWeaponArc.Prow, IsTorpedo = true });

            // Shields UP -> picks Dorsal Lance shield stripper
            var w1 = OrdnanceArcLogic.PickBestWeapon(ship, targetFacingShieldHp: 60, forwardCorridorBlockedByAllyOrAsteroid: false);
            Assert.Equal("Dorsal Lance", w1!.Name);

            // Shields DOWN -> flips to heavy Broadside
            var w2 = OrdnanceArcLogic.PickBestWeapon(ship, targetFacingShieldHp: 0, forwardCorridorBlockedByAllyOrAsteroid: false);
            Assert.Equal("Starboard Macro", w2!.Name);

            // Torpedo corridor blocked by allied escort/asteroid -> torpedo rejected
            ship.Weapons.RemoveAll(w => !w.IsTorpedo);
            Assert.Null(OrdnanceArcLogic.PickBestWeapon(ship, targetFacingShieldHp: 0, forwardCorridorBlockedByAllyOrAsteroid: true));
        }

        [Fact]
        public void BridgePostEvaluator_TriggersEnginseerRepairBelowThreshold_AndHelmsmanWhenNoArcs()
        {
            var settings = new CoreSettings { SpaceRepairThresholdPercent = 65 };
            var ship = new ShipSnapshot { HullHp = 50, HullMaxHp = 100 };
            ship.BridgeAbilities.Add(new BridgePostAbilitySnapshot { Name = "Emergency Repair", IsRepair = true });
            ship.BridgeAbilities.Add(new BridgePostAbilitySnapshot { Name = "New Heading", IsHelmsmanBoost = true });

            var repair = BridgePostLogic.PickPreMovementAbility(ship, settings, anyWeaponArcLinedUp: true);
            Assert.Equal("Emergency Repair", repair!.Name);

            ship.HullHp = 100;
            var helm = BridgePostLogic.PickPreMovementAbility(ship, settings, anyWeaponArcLinedUp: false);
            Assert.Equal("New Heading", helm!.Name);
        }
    }
}
