using SofiasAISuite.Core.Snapshots;

namespace SofiasAISuite.Tests.Builders
{
    public static class UnitBuilder
    {
        public static UnitSnapshot CreateLordCaptain(string id = "mc-1") => new UnitSnapshot
        {
            UniqueId = id,
            Name = "Lord Captain",
            IsMainCharacter = true,
            IsInPlayerParty = true,
            Hp = 100,
            MaxHp = 100,
            Ap = 4,
            Mp = 8f,
            InitiativePriority = 20.0
        };

        public static UnitSnapshot CreateCompanion(string id, string name, double init = 15.0) => new UnitSnapshot
        {
            UniqueId = id,
            Name = name,
            IsMainCharacter = false,
            IsInPlayerParty = true,
            Hp = 100,
            MaxHp = 100,
            Ap = 4,
            Mp = 8f,
            InitiativePriority = init
        };

        public static UnitSnapshot CreateKibellah() => new UnitSnapshot
        {
            UniqueId = "kibellah-1",
            Name = "Kibellah",
            IsInPlayerParty = true,
            PrimaryIsMelee = true,
            Hp = 80,
            MaxHp = 80,
            Archetypes = { "Bladedancer", "Executioner" }
        };

        public static UnitSnapshot CreateUlfar2x2() => new UnitSnapshot
        {
            UniqueId = "ulfar-1",
            Name = "Ulfar",
            IsInPlayerParty = true,
            PrimaryIsMelee = true,
            SizeWidth = 2,
            SizeHeight = 2,
            Hp = 160,
            MaxHp = 160,
            Archetypes = { "ArchMilitant" }
        };

        public static UnitSnapshot CreateEnemy(string id, string name, int hp = 40, bool isBoss = false, double init = 12.0) => new UnitSnapshot
        {
            UniqueId = id,
            Name = name,
            IsInPlayerParty = false,
            Hp = hp,
            MaxHp = hp,
            IsBossOrMiniBoss = isBoss,
            InitiativePriority = init
        };
    }
}
