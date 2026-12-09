using System;

namespace DeepCarve.Corel.Tools
{
    /// <summary>Stops a tool with a message for the user (nothing went wrong: e.g. nothing was selected).</summary>
    public sealed class ToolStop : Exception
    {
        public ToolStop(string message) : base(message) { }
    }
}
