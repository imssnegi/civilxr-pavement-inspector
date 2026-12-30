using System;

namespace CivilXR
{
    // A persisted operator-supplied *independent validation result*, not a
    // calibration inferred from the Quest depth map. No live profile is shipped.
    [Serializable]
    public sealed class CalibrationProfile
    {
        public const int CurrentSchema=1;
        public int schema;
        public string hardwareKey, softwareKey, conditionsKey, evidenceId, validUntilUtc;
        public float verticalBoundMm, minRangeM, maxRangeM, minDownCosine;
        public bool independentHoldoutPassed, registrationPassed, frameFreshnessPassed;

        static bool Present(string value) => !string.IsNullOrWhiteSpace(value);
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public bool Matches(string hardware,string software,string conditions,DateTimeOffset now)
        {
            return schema==CurrentSchema && Present(hardware) && Present(software) &&
                Present(conditions) && Present(evidenceId) &&
                string.Equals(hardwareKey,hardware,StringComparison.Ordinal) &&
                string.Equals(softwareKey,software,StringComparison.Ordinal) &&
                string.Equals(conditionsKey,conditions,StringComparison.Ordinal) &&
                independentHoldoutPassed && registrationPassed && frameFreshnessPassed &&
                DateTimeOffset.TryParseExact(validUntilUtc,"O",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,out var until) && now<until &&
                Finite(verticalBoundMm) && verticalBoundMm>0 &&
                Finite(minRangeM) && Finite(maxRangeM) && minRangeM>=.6f && maxRangeM<=3.1f &&
                minRangeM<maxRangeM && Finite(minDownCosine) && minDownCosine>=.42f && minDownCosine<=1;
        }
        public bool Covers(float nearest,float furthest,float down)
        {
            return Finite(nearest) && Finite(furthest) && Finite(down) &&
                nearest<=furthest && nearest>=minRangeM && furthest<=maxRangeM &&
                down>=minDownCosine && down<=1.001f;
        }
    }
}
