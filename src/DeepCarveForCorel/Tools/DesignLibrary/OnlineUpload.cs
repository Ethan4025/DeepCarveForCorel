using System.Threading.Tasks;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// STAND-IN (branch design-library-docker only): the real upload to the online library (library-contract.md, "Upload")
    /// is written in another branch, and its file replaces this one when the branches are merged. Same signature; it sends
    /// nothing and answers "Not available yet".
    /// </summary>
    internal static class OnlineUpload
    {
        internal sealed class Result
        {
            public bool Ok;
            public string Message;
            public string Id;
        }

        internal static Task<OnlineUpload.Result> SendAsync(LibraryItem item, string cdrPath, string pngPath, string audience) =>
            Task.FromResult(new Result { Ok = false, Message = "Not available yet" });
    }
}
