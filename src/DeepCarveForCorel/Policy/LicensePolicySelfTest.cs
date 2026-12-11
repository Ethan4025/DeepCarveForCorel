using System;
using System.Collections.Generic;
using DeepCarve.Corel.Policy;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The license policy of this build (run by tools\check-build.ps1 in both editions; docs\Trial-Merge.md).
    /// Full: the Full policy, deciding nothing, so the tools open without a sign-in exactly as before, and no trial code
    ///       or deepcarve.design address is in this DLL at all.
    /// Trial: the Trial policy, deciding through the trial gate on a throw-away key (LicenseSelfTest.ThroughPolicy): active
    ///       -> open, expired / revoked -> locked, a confirmed sign-in -> open. Never calls a real website.
    /// </summary>
    internal static class LicensePolicySelfTest
    {
        public static string[] SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var policy = LicensePolicy.Current;
            var asm = typeof(LicensePolicy).Assembly;
#if DEEPCARVE_TRIAL
            Check(policy is TrialPolicy && policy.Name == "Trial", "a Trial build does not use the Trial policy");
            fails.AddRange(DeepCarve.Licensing.LicenseSelfTest.ThroughPolicy(() =>
            {
                var decided = policy.Decides(out var open, out _);
                return new[] { decided, open };
            }));
#else
            Check(policy is FullPolicy && policy.Name == "Full", "a Full build does not use the Full policy");
            Check(!policy.Decides(out var open, out var words) && open && words == null, "the Full policy decides");
            Check(!policy.Prompt(), "the Full policy shows a prompt");
            Check(asm.GetType("DeepCarve.Corel.Policy.TrialPolicy") == null, "a Full build carries the Trial policy");
            foreach (var t in SafeTypes(asm))
                if (t.Namespace == "DeepCarve.Licensing") { Check(false, "a Full build carries trial code: " + t.FullName); break; }
            Check(SubscriptionLock.Open(out _), "the Full edition locks the tools without a sign-in (it never did)");
#endif
            return fails.ToArray();
        }

        private static IEnumerable<Type> SafeTypes(System.Reflection.Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (System.Reflection.ReflectionTypeLoadException ex) { return Array.FindAll(ex.Types, t => t != null); }
        }
    }
}
