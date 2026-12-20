using System;

namespace ProjectW.MilestonePrototype
{
    public readonly struct CrewPortraitRecipe
    {
        public readonly int Hair;
        public readonly int Suit;
        public readonly int Eyes;
        public readonly int Brows;
        public readonly int Mouth;
        public readonly int Accessory;
        public readonly int HairColor;

        public CrewPortraitRecipe(int hair, int suit, int eyes, int brows, int mouth,
            int accessory, int hairColor)
        {
            Hair = hair;
            Suit = suit;
            Eyes = eyes;
            Brows = brows;
            Mouth = mouth;
            Accessory = accessory;
            HairColor = hairColor;
        }

        public string Signature =>
            $"{Hair}:{Suit}:{Eyes}:{Brows}:{Mouth}:{Accessory}:{HairColor}";
    }

    public static class CrewPortraitCatalog
    {
        public const int CurrentVersion = 1;
        public const int HairCount = 8;
        public const int HairColorCount = 8;
        public const int VariantCount = 4;
        public const int CompleteCount = 12;
        public const int AssetCount = HairCount * 3 + 1 + VariantCount * 11 + CompleteCount;
        private const string Root = "portraits/crew/office/v1/";

        public static CrewPortraitRecipe Recipe(int seed)
        {
            int normalized = seed <= 0 ? 1 : seed;
            return new CrewPortraitRecipe(
                Variant(normalized, 17, HairCount),
                Variant(normalized, 31, VariantCount),
                Variant(normalized, 61, VariantCount),
                Variant(normalized, 79, VariantCount),
                Variant(normalized, 97, VariantCount),
                Variant(normalized, 113, VariantCount),
                Variant(normalized, 131, HairColorCount));
        }

        public static int StableSeedForRosterSlot(int slot) => 1001 + Math.Max(0, slot);

        public static string CompleteAddress(int seed)
        {
            int slot = seed >= 1001 && seed <= 1012
                ? seed - 1000
                : PositiveModulo(seed, CompleteCount) + 1;
            return Root + "complete-" + slot.ToString("00");
        }

        public static string[] LayerAddresses(int seed, int fatigue, int injuryDays)
        {
            CrewPortraitRecipe recipe = Recipe(seed);
            int status = StatusVariant(fatigue, injuryDays);
            return new[]
            {
                Address("hair-back", recipe.Hair),
                Address("suit", recipe.Suit),
                Address("face", 1),
                Address("hair-front", recipe.Hair),
                Address("eyes-left", recipe.Eyes),
                Address("eyes-right", recipe.Eyes),
                Address("brows-left", recipe.Brows),
                Address("brows-right", recipe.Brows),
                Address("mouth", recipe.Mouth),
                Address("cheek-left", recipe.Accessory),
                Address("cheek-right", recipe.Accessory),
                Address("accessory", recipe.Accessory),
                Address("status-left", status),
                Address("status-right", status),
                Address("hair-decoration", recipe.Hair)
            };
        }

        public static string AddressForAsset(int index)
        {
            if (index < 0 || index >= AssetCount) return string.Empty;
            if (index < HairCount) return Address("hair-back", index + 1);
            index -= HairCount;
            if (index < VariantCount) return Address("suit", index + 1);
            index -= VariantCount;
            if (index == 0) return Address("face", 1);
            index -= 1;
            if (index < HairCount) return Address("hair-front", index + 1);
            index -= HairCount;
            string[] groups =
            {
                "eyes-left", "eyes-right", "brows-left", "brows-right", "mouth",
                "cheek-left", "cheek-right", "accessory", "status-left", "status-right"
            };
            foreach (string group in groups)
            {
                if (index < VariantCount) return Address(group, index + 1);
                index -= VariantCount;
            }
            if (index < HairCount) return Address("hair-decoration", index + 1);
            index -= HairCount;
            return Root + "complete-" + (index + 1).ToString("00");
        }

        public static int StatusVariant(int fatigue, int injuryDays)
        {
            if (injuryDays > 0 || fatigue >= 80) return 4;
            if (fatigue >= 55) return 3;
            if (fatigue >= 30) return 2;
            return 1;
        }

        private static string Address(string group, int variant) =>
            Root + group + "-" + variant.ToString("00");

        private static int Variant(int seed, int salt, int count)
        {
            unchecked
            {
                uint value = (uint)seed + (uint)salt * 0x9e3779b9u;
                value ^= value >> 16;
                value *= 0x7feb352du;
                value ^= value >> 15;
                value *= 0x846ca68bu;
                value ^= value >> 16;
                return (int)(value % (uint)count) + 1;
            }
        }

        private static int PositiveModulo(int value, int modulo)
        {
            int result = value % modulo;
            return result < 0 ? result + modulo : result;
        }
    }
}
