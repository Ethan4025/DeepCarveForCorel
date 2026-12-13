namespace DeepCarve.Licensing
{
    /// <summary>
    /// The trial key pair's public key (its own pair, not deepcarve.online's), in ONE place for the add-on's trial gate
    /// (LicenseGate) and the registration setup, which checks the signed answer before it keeps it (TrialStart).
    /// Built in (2026-12-11): deepcarve.design's trial key pair, checked against the site's signing key, so the trial
    /// gate is ON in every Trial build (the Full edition does not compile this file at all). A new pair: `npm run
    /// key:public` in the deepcarve-design folder prints the modulus and exponent; paste them here, rebuild and release.
    /// Self-tests never rely on this key: they sign with a throw-away key and use <see cref="UseForTest"/>.
    /// </summary>
    internal static class TrialPublicKey
    {
        /// <summary>RSA modulus, standard base64.</summary>
        internal const string BuiltModulus =
            "sGwJNjrNOWTTXLPcgflOfASPNXXXiVDJi/55PsUOM45khCj6pwF1OwM6K/ZtNunICL8XUAJLx8qPN0x7J+AIIHw/A1+hXpsUe/kqZ+illJ5rUzeoAN8db3+qNel6x6yK3nyVXzgVi0RSLugO/z3h4kkoAa8LsivqDTUnutBAOt/X8v1tSiXXzUQ9WTacNAM1CZUcDp1hdIKb4sq6xCUYJnUovz/8lOrRLiaT9g6b1pOAlHGnMg5zbkbERtkGHWjezqfknsejEwrZF4B2WJt1gOyoQM5796vaIkl3scbzrygx4zpvV28I76aDQMdStN3Ma5NykiM5i1fkmbes3gKu0Q==";
        /// <summary>The exponent, standard base64, usually "AQAB".</summary>
        internal const string BuiltExponent = "AQAB";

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
