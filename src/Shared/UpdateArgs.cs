using System;

namespace DeepCarve.Shared
{
    /// <summary>
    /// The command line of DeepCarveSetup.exe when the add-on starts it for an update (owner, 2026-12-09: "Ask, install on
    /// close"): <c>/waitpid &lt;CorelDRAW's process id&gt; /quiet /log "&lt;Documents&gt;\DeepCarve\Updates\update.log"</c>.
    /// Shared by the add-on (which writes it, and checks it in its self-test) and setup (which reads it). Anything else on
    /// the command line (a shop setup file, --copy) is left to setup's other modes.
    /// </summary>
    internal sealed class UpdateArgs
    {
        /// <summary>The CorelDRAW process to wait for; 0 when not given.</summary>
        public int WaitPid { get; private set; }

        /// <summary>No window: install when CorelDRAW has closed and write each step to <see cref="Log"/>.</summary>
        public bool Quiet { get; private set; }

        /// <summary>The update log (in the user's Documents); null when not given.</summary>
        public string Log { get; private set; }

        /// <summary>Reads /waitpid N, /quiet and /log path (also with "-" or "--" in front, any case).</summary>
        public static UpdateArgs Parse(string[] args)
        {
            var a = new UpdateArgs();
            if (args == null) return a;
            for (int i = 0; i < args.Length; i++)
            {
                var word = (args[i] ?? "").Trim().TrimStart('/', '-').ToLowerInvariant();
                switch (word)
                {
                    case "waitpid":
                        if (i + 1 < args.Length && int.TryParse(args[i + 1], out var pid) && pid > 0) { a.WaitPid = pid; i++; }
                        break;
                    case "quiet":
                        a.Quiet = true;
                        break;
                    case "log":
                        if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1])) { a.Log = args[i + 1].Trim().Trim('"'); i++; }
                        break;
                }
            }
            return a;
        }

        /// <summary>The arguments the add-on passes to setup (the log path quoted).</summary>
        public static string Build(int waitPid, string log)
            => "/waitpid " + waitPid + " /quiet /log \"" + (log ?? "").Replace("\"", "") + "\"";
    }
}
