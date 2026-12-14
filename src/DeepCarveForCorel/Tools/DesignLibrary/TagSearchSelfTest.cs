using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks of the design library's search and folder rules (<see cref="TagSearch"/>, library-contract.md "Search")
    /// without CorelDRAW or the website (tools\check-build.ps1 runs <see cref="SelfTest"/>): the owner's examples ("cross
    /// with roses", "roses cross", "cross with flower", "flower cross", "floral crucifix"), the singular rules, stop words,
    /// prefixes, ranking, folders under every tag and its ancestors, a tag with two parents, a cycle in the data.
    /// </summary>
    public static class TagSearchSelfTest
    {
        // a part of the stock taxonomy (website lib/assets/tags.js), as the catalogue sends it
        private const string Taxonomy = @"[
          { ""id"": ""religious"", ""name"": ""Religious"", ""parents"": [], ""words"": [""faith"", ""christian""] },
          { ""id"": ""crosses"", ""name"": ""Crosses"", ""parents"": [""religious""], ""words"": [""cross"", ""crucifix""] },
          { ""id"": ""praying-hands"", ""name"": ""Praying hands"", ""parents"": [""religious""], ""words"": [""hands"", ""prayer""] },
          { ""id"": ""flowers"", ""name"": ""Flowers"", ""parents"": [], ""words"": [""flower"", ""floral"", ""bouquet""] },
          { ""id"": ""roses"", ""name"": ""Roses"", ""parents"": [""flowers""], ""words"": [""rose""] },
          { ""id"": ""lilies"", ""name"": ""Lilies"", ""parents"": [""flowers"", ""religious""], ""words"": [""lily"", ""easter""] },
          { ""id"": ""animals"", ""name"": ""Animals"", ""parents"": [], ""words"": [] },
          { ""id"": ""dogs"", ""name"": ""Dogs"", ""parents"": [""animals""], ""words"": [""dog"", ""puppy""] },
          { ""id"": ""loop-a"", ""name"": ""Loop A"", ""parents"": [""loop-b""], ""words"": [] },
          { ""id"": ""loop-b"", ""name"": ""Loop B"", ""parents"": [""loop-a""], ""words"": [] },
          { ""name"": ""no id"" }
        ]";

        private sealed class Item
        {
            public string Id, Name;
            public string[] Tags;
        }

        public static List<string> SelfTest()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add(what); }
            try { Words(Check); } catch (Exception ex) { bad.Add("words: " + ex.Message); }
            try { Search(Check); } catch (Exception ex) { bad.Add("search: " + ex.Message); }
            try { Folders(Check); } catch (Exception ex) { bad.Add("folders: " + ex.Message); }
            return bad;
        }

        private static TagSet Tags() => TagSet.From(JArray.Parse(Taxonomy));

        private static void Words(Action<bool, string> Check)
        {
            Check(TagSearch.Singular("lilies") == "lily", "singular: lilies -> lily");
            Check(TagSearch.Singular("crosses") == "cross", "singular: crosses -> cross");
            Check(TagSearch.Singular("boxes") == "box" && TagSearch.Singular("churches") == "church" && TagSearch.Singular("bushes") == "bush", "singular: xes, ches, shes");
            Check(TagSearch.Singular("roses") == "rose" && TagSearch.Singular("flowers") == "flower", "singular: trailing s");
            Check(TagSearch.Singular("cross") == "cross" && TagSearch.Singular("cactus") == "cactus" && TagSearch.Singular("iris") == "iris", "singular: ss, us, is kept");
            Check(TagSearch.Singular("gas") == "gas" && TagSearch.Singular("bus") == "bus", "singular: 3 letters kept");
            Check(TagSearch.Words("Cross with Roses & the Lilies!").SequenceEqual(new[] { "cross", "rose", "lily" }), "words: lowercase, stop words, split, singular");
            Check(TagSearch.Words("praying-hands").SequenceEqual(new[] { "praying", "hand" }), "words: split on -");
            Check(TagSearch.Words("  ").Count == 0 && TagSearch.Words(null).Count == 0, "words: none");
            var t = Tags();
            Check(t["roses"] != null && t["no id"] == null && t.All.Count() == 10, "tags: read, the one with no id left out");
            Check(t.WithAncestors("roses").OrderBy(x => x).SequenceEqual(new[] { "flowers", "roses" }), "ancestors of roses");
            Check(t.WithAncestors("loop-a").Count == 2, "ancestors: a cycle is not followed twice");
            Check(TagSet.From(null).All.Count() == 0, "tags: none in the catalogue");
        }

        private static readonly Item[] Items =
        {
            new Item { Id = "1", Name = "Cross with roses", Tags = new[] { "crosses", "roses" } },
            new Item { Id = "2", Name = "Rose bouquet", Tags = new[] { "roses" } },
            new Item { Id = "3", Name = "Plain cross", Tags = new[] { "crosses" } },
            new Item { Id = "4", Name = "Easter lily", Tags = new[] { "lilies" } },
            new Item { Id = "5", Name = "Puppy", Tags = new[] { "dogs" } },
            new Item { Id = "6", Name = "Garden", Tags = new[] { "unknown-tag" } },
        };

        private static string Ids(string q) =>
            string.Join(",", TagSearch.Search(Items, q, i => i.Name, i => i.Tags, Tags()).Select(i => i.Id));

        private static void Search(Action<bool, string> Check)
        {
            // the owner's examples (2026-12-13): the cross with roses is found by each
            foreach (var q in new[] { "cross with roses", "roses cross", "cross with flower", "flower cross", "floral crucifix" })
                Check(Ids(q).Split(',').Contains("1"), "search: \"" + q + "\" finds the cross with roses (got " + Ids(q) + ")");
            Check(Ids("cross with roses") == "1", "search: \"cross with roses\" finds only the cross with roses (got " + Ids("cross with roses") + ")");
            Check(Ids("roses cross") == "1", "search: \"roses cross\" finds only it");
            Check(Ids("floral crucifix") == "1", "search: \"floral crucifix\" finds only it");
            // rank: all words in the name first, then by name
            Check(Ids("cross") == "1,3", "search: by name when both have the word in the name (got " + Ids("cross") + ")");
            Check(Ids("religious") == "1,4,3", "search: by name when none has it in the name (got " + Ids("religious") + ")");
            Check(Ids("rose") == "1,2", "search: rose in both names, by name (got " + Ids("rose") + ")");
            Check(Ids("flower") == "1,4,2", "search: flowers by ancestors, lilies under two parents (got " + Ids("flower") + ")");
            Check(Ids("easter") == "4", "search: a tag's words");
            Check(Ids("puppies") == "5", "search: puppies -> puppy");
            Check(Ids("bouquet").Split(',').OrderBy(x => x).SequenceEqual(new[] { "1", "2", "4" }), "search: an ancestor's words (got " + Ids("bouquet") + ")");
            Check(Ids("bouquet").StartsWith("2,", StringComparison.Ordinal), "search: the one with the word in its name first (got " + Ids("bouquet") + ")");
            Check(Ids("cro") == "1,3", "search: a prefix of 3 letters");
            Check(Ids("cr") == "", "search: a prefix of 2 letters is not enough (got " + Ids("cr") + ")");
            Check(Ids("cross dog") == "", "search: every word must match");
            Check(Ids("the with") == Ids(""), "search: only stop words is no search");
            Check(Ids("") == "1,4,6,3,5,2", "search: empty gives all by name (got " + Ids("") + ")");
            Check(Ids("unknown") == "6", "search: an unknown tag id still counts");
            Check(Ids("ROSES, CROSS!") == "1", "search: case and punctuation");
        }

        private static void Folders(Action<bool, string> Check)
        {
            var t = Tags();
            var keys = TagSearch.FolderKeys(new[] { "crosses", "roses" }, t);
            Check(keys.SetEquals(new[] { "religious", "religious/crosses", "flowers", "flowers/roses" }), "folders: the cross with roses is under both tags and their ancestors (got " + string.Join(" ", keys) + ")");
            var lily = TagSearch.FolderKeys(new[] { "lilies" }, t);
            Check(lily.SetEquals(new[] { "flowers", "flowers/lilies", "religious", "religious/lilies" }), "folders: a tag with two parents is under both (got " + string.Join(" ", lily) + ")");
            Check(TagSearch.InFolder("flowers/roses", new[] { "crosses", "roses" }, t) && TagSearch.InFolder("religious", new[] { "crosses", "roses" }, t)
                  && !TagSearch.InFolder("animals", new[] { "crosses", "roses" }, t) && TagSearch.InFolder("", new string[0], t), "folders: in a folder");
            Check(TagSearch.PathName("flowers/roses", t) == "Flowers / Roses", "folders: path names");
            var tree = TagSearch.Folders(t, Items.Select(i => (IEnumerable<string>)i.Tags), hideEmpty: true);
            var shape = string.Join(" ", tree.Select(f => f.Path + ":" + f.Count));
            Check(shape == "animals:1 animals/dogs:1 flowers:3 flowers/lilies:1 flowers/roses:2 religious:3 religious/crosses:2 religious/lilies:1",
                  "folders: the tree, empty ones left out (got " + shape + ")");
            Check(tree.First(f => f.Path == "flowers/roses").Depth == 1 && tree.First(f => f.Path == "flowers").Name == "Flowers", "folders: depth and name");
            var all = TagSearch.Folders(t, Items.Select(i => (IEnumerable<string>)i.Tags), hideEmpty: false);
            Check(all.Any(f => f.Path == "religious/praying-hands" && f.Count == 0), "folders: empty ones kept when asked");
            Check(!all.Any(f => f.Path.Contains("loop")), "folders: a cycle with no top is not shown (and does not hang)");
        }
    }
}
