using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.InputAudit
{
    /// <summary>
    /// Guards against the two costliest habits. Searching the scene inside a per-frame method must be on the reviewed list,
    /// with the text that shows it cannot run every frame for ever; LINQ is not used in the app at all. Only the bodies of
    /// the per-frame methods are read, not what they call: a lookup hidden in a helper still needs a reviewer.
    /// </summary>
    public class PerFrameCostTests
    {
        private struct Allowed
        {
            public int Lookups;
            public string Check; // must appear in the file
            public Allowed(int lookups, string check) { Lookups = lookups; Check = check; }
        }

        private static readonly Dictionary<string, Allowed> List = new Dictionary<string, Allowed>
        {
            { "Cinema/Screen/CinemaScreen.cs", new Allowed(1, "_nextRigLookup") },
            { "Experiments/FiveButton/FiveButtonTest.cs", new Allowed(2, "_nextLookup") },
            { "Experiments/PlaceObjects/PlaceObjectsController.cs", new Allowed(3, "_nextFiveButtonCheck") },
            { "Foveation/FoveationRunner.cs", new Allowed(1, "_nextRigLookup") },
            { "Hands/HandView.cs", new Allowed(2, "_nextLookup") },
            { "Hands/HandViewBootstrap.cs", new Allowed(1, "_nextLookup") },
            { "Interaction/GazeBootstrapRunner.cs", new Allowed(2, "MaxFrames") }, // gives up and removes itself
            { "Keyboard/VrKeyboardController.cs", new Allowed(1, "_nextLookup") },
            { "Notifications/NotificationToastView.cs", new Allowed(1, "_nextHeadLookup") },
            { "Passthrough/PassthroughController.cs", new Allowed(1, "_nextDriverLookup") },
            { "Room/Boundary/BoundaryController.cs", new Allowed(2, "_nextSearch") },
            { "Room/Reskin/ReskinHands.cs", new Allowed(1, "_nextLookup") },
        };

        private static readonly Regex PerFrame = new Regex(@"\bvoid\s+(Update|LateUpdate|FixedUpdate|RunUpdate|OnBeginCamera)\s*\(");
        private static readonly Regex Lookup = new Regex(@"\bFind(First|Any)?ObjectByType|\bFindObjects?(ByType|OfType)|\bFindObjectOfType|GameObject\.Find");

        internal static int LookupsPerFrame(string source)
        {
            int count = 0;
            foreach (Match m in PerFrame.Matches(source))
            {
                int open = source.IndexOf('{', m.Index);
                int semicolon = source.IndexOf(';', m.Index);
                if (open < 0 || (semicolon >= 0 && semicolon < open)) continue; // a declaration or "=>" one-liner
                int depth = 0, end = open;
                for (; end < source.Length; end++)
                {
                    if (source[end] == '{') depth++;
                    else if (source[end] == '}' && --depth == 0) break;
                }
                count += Lookup.Matches(source.Substring(open, end - open)).Count;
            }
            return count;
        }

        private static IEnumerable<KeyValuePair<string, string>> Sources()
        {
            string root = Path.Combine(Application.dataPath, "Scripts");
            var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories);
            Assert.Greater(files.Length, 50, "the scripts were not found");
            return files.Select(f => new KeyValuePair<string, string>(f.Substring(root.Length + 1).Replace('\\', '/'), File.ReadAllText(f)));
        }

        [Test]
        public void SceneLookupsInPerFrameMethods_AreReviewed()
        {
            var found = new List<string>();
            foreach (var file in Sources())
            {
                int n = LookupsPerFrame(file.Value);
                if (n == 0) continue;
                Allowed allowed;
                Assert.IsTrue(List.TryGetValue(file.Key, out allowed) && n <= allowed.Lookups,
                    file.Key + " searches the scene inside a per-frame method. Keep the result, try at most once a second while " +
                    "it is missing, then add it to PerFrameCostTests.");
                StringAssert.Contains(allowed.Check, file.Value, file.Key + " lost its limit");
                found.Add(file.Key);
            }
            CollectionAssert.AreEquivalent(List.Keys, found, "the reviewed list names files that no longer search per frame");
        }

        [Test]
        public void TheAppDoesNotUseLinq()
        {
            foreach (var file in Sources())
                StringAssert.DoesNotContain("System.Linq", file.Value, file.Key + ": LINQ makes garbage; write the loop.");
        }

        [Test]
        public void TheScannerSeesALookup()
        {
            Assert.AreEqual(1, LookupsPerFrame("void Update()\n{\n if (x) { x = FindFirstObjectByType<A>(); }\n}\nvoid Start() { FindFirstObjectByType<A>(); }"));
        }
    }
}
