using System.Collections.Generic;

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// The consonant digraphs a room can hide: two letters that make one
    /// sound. Each entry lists how a player might say that sound and how a
    /// speech recognizer might write it down (bare sounds like "shh" are
    /// often transcribed as a short word, so a few starter words count too),
    /// plus an example word for the hint.
    /// </summary>
    public static class IsoDigraphs
    {
        public struct Digraph
        {
            public string Letters;      // "SH"
            public string Sound;        // how the hint writes the sound
            public string Example;      // a word that starts (or ends) with it
            public string[] SpokenForms;
        }

        public static readonly Digraph[] All =
        {
            new Digraph { Letters = "SH", Sound = "sh", Example = "ship",
                          SpokenForms = new[] { "sh", "shh", "shhh", "ssh", "shush", "shuh", "ship", "she", "shoe", "shop" } },
            new Digraph { Letters = "CH", Sound = "ch", Example = "chip",
                          SpokenForms = new[] { "ch", "chh", "chuh", "chu", "chi", "chip", "chin", "chop", "chew" } },
            new Digraph { Letters = "TH", Sound = "th", Example = "thumb",
                          SpokenForms = new[] { "th", "thh", "thuh", "the", "thumb", "thin", "thing", "think" } },
            new Digraph { Letters = "WH", Sound = "wh", Example = "whale",
                          SpokenForms = new[] { "wh", "wuh", "wha", "what", "whale", "when", "wheel", "why" } },
            new Digraph { Letters = "PH", Sound = "f", Example = "phone",
                          SpokenForms = new[] { "ph", "f", "ff", "fff", "fuh", "phone", "photo", "fun" } },
            new Digraph { Letters = "CK", Sound = "k", Example = "duck",
                          SpokenForms = new[] { "ck", "k", "kuh", "kk", "duck", "back", "kick", "sock" } },
            new Digraph { Letters = "NG", Sound = "ng", Example = "ring",
                          SpokenForms = new[] { "ng", "ing", "ung", "ang", "ring", "sing", "king", "song" } },
        };

        public static bool TryGet(string letters, out Digraph digraph)
        {
            foreach (Digraph d in All)
                if (d.Letters == letters) { digraph = d; return true; }
            digraph = default;
            return false;
        }

        public static IReadOnlyList<string> SpokenFormsFor(string letters)
            => TryGet(letters, out Digraph d) ? d.SpokenForms : new string[0];

        /// <summary>Every letter used by some digraph, for biasing letter picks toward them.</summary>
        public static readonly string Letters = "SHCTWPKNG";
    }
}
