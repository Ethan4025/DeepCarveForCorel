using System.Collections.Generic;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Where the shop library would be sent to an online library: the rules only. Owner, 2026-12-09: there is no online
    /// library yet, we will sync them; the target is added when that library exists. Until then no
    /// <see cref="ILibrarySyncTarget"/> is registered, so nothing is ever sent and no website is called. Shop-only items
    /// (anything from Monu-Cad, owner, 2026-12-09) never sync.
    /// </summary>
    internal static class LibrarySync
    {
        /// <summary>The online library to send to. Always null in this version: there is none yet.</summary>
        internal static ILibrarySyncTarget Target => null;

        /// <summary>True when the item may go to the online library: not shop only, not kept in a Monu-Cad folder (review
        /// fix: the folder alone is enough, owner, 2026-12-09), and allowed.</summary>
        internal static bool MaySync(LibraryItem it) =>
            it != null && !it.ShopOnly && !LibraryStore.IsMonuCadFolder(it.Folder) && (it.Sync?.Allowed ?? false);

        /// <summary>The items that may sync and have a version newer than the one last sent.</summary>
        internal static List<LibraryItem> Waiting(IEnumerable<LibraryItem> items) =>
            (items ?? Enumerable.Empty<LibraryItem>()).Where(i => MaySync(i) && i.Version > (i.Sync?.SyncedVersion ?? 0)).ToList();

        /// <summary>Every item of the library at <paramref name="root"/> waiting to be sent (both kinds).</summary>
        internal static List<LibraryItem> Waiting(string root) =>
            Waiting(LibraryStore.List(root, LibraryItem.Monument).Concat(LibraryStore.List(root, LibraryItem.Emblem)));
    }

    /// <summary>
    /// An online library the shop library can be sent to (none yet: owner, 2026-12-09, "we will sync them"). Send gets
    /// the item's details and the paths of its files (.cdr, .png, .json); it is only ever given items
    /// <see cref="LibrarySync.MaySync"/> allows.
    /// </summary>
    internal interface ILibrarySyncTarget
    {
        void Send(LibraryItem item, IList<string> files);
    }
}
