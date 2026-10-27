using System.Globalization;
using UnityEngine;

namespace Gameplay.Combat
{
    /// <summary>
    /// Cooldown text on skill buttons: whole seconds rounded up, and tenths during the last second.
    /// </summary>
    public static class SkillCooldownFormat
    {
        private const float HiddenBelowSeconds = 0.05f;
        // Absorbs float error so 0.9f * 10 stays 9 instead of rounding up to 10.
        private const float Epsilon = 0.0001f;

        public static string Format(float remainingSeconds)
        {
            if (remainingSeconds <= HiddenBelowSeconds)
                return string.Empty;

            int tenths = Mathf.CeilToInt(remainingSeconds * 10f - Epsilon);
            if (tenths < 10)
                return "0." + tenths.ToString(CultureInfo.InvariantCulture);

            return Mathf.CeilToInt(remainingSeconds - Epsilon).ToString(CultureInfo.InvariantCulture);
        }
    }
}
