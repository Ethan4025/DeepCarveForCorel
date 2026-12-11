namespace DeepCarve.Licensing
{
    /// <summary>
    /// The trial key pair's public key (its own pair, not deepcarve.online's), in ONE place for the add-on's trial gate
    /// (LicenseGate) and the registration setup, which checks the signed answer before it keeps it (TrialStart). From the
    /// website: `npm run key:public` in the deepcarve-design folder prints the modulus and exponent; paste them here and
    /// rebuild. Empty: the trial gate is off (nothing locked, removed or called) and setup keeps only the key.
    /// </summary>
    internal static class TrialPublicKey
    {
        /// <summary>RSA modulus, standard base64.</summary>
        internal const string BuiltModulus = "";
        /// <summary>The exponent, standard base64, usually "AQAB".</summary>
        internal const string BuiltExponent = "";

        private static string _testModulus, _testExponent;

        public static string Modulus => _testModulus ?? BuiltModulus;
        public static string Exponent => _testExponent ?? BuiltExponent;
        public static bool HasKey => Modulus.Length > 0 && Exponent.Length > 0;

        /// <summary>Self-tests only: a throw-away key in place of the built-in one (null, null: back to the built-in one).</summary>
        internal static void UseForTest(string modulus, string exponent)
        {
            _testModulus = modulus;
            _testExponent = exponent;
        }
    }
}
