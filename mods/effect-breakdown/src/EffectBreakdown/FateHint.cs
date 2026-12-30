using System.Collections.Generic;
using System.Globalization;
using ShapeOfDreamsMods;

namespace EffectBreakdown
{
    internal enum FateStatus
    {
        Hidden,
        Unknown,
        Replace,
        AlreadyReplaced,
        NoAlternative,
        Exhausted,
        CharacterSkill
    }

    internal readonly struct FateHint
    {
        internal readonly FateStatus Status;
        internal bool CanReplace => Status == FateStatus.Replace;

        internal FateHint(FateStatus item, int? uses)
        {
            Status = item switch
            {
                FateStatus.Hidden or FateStatus.AlreadyReplaced or FateStatus.CharacterSkill => item,
                _ when uses <= 0 => FateStatus.Exhausted,
                FateStatus.Replace when !uses.HasValue => FateStatus.Unknown,
                _ => item
            };
        }

        internal static FateStatus CheckPool(string current, IReadOnlyList<string> pool, HashSet<string> excluded = null)
        {
            if (pool == null)
                return FateStatus.Unknown;

            foreach (string candidate in pool)
                if (candidate != current && excluded?.Contains(candidate) != true)
                    return FateStatus.Replace;
            return FateStatus.NoAlternative;
        }

        internal string MarkEquipped(string description, CultureInfo culture)
        {
            if (!CanReplace)
                return description;
            string hint = "<size=90%><color=#80ebbe>" + TooltipText.Get(culture, "FateAvailable") + "</color></size>";
            return string.IsNullOrWhiteSpace(description) ? hint : hint + "\n\n" + description.TrimStart();
        }

        internal string GroundAction(string original, CultureInfo culture) =>
            CanReplace ? TooltipText.Get(culture, "FateReplace") : original;
    }
}
