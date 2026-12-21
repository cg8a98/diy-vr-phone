using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    /// <summary>
    /// The listener only works if the merged APK manifest has the service with the bind permission. These tests check the
    /// library's own manifest, which Unity merges into the app manifest; CI should also check the built APK (see the PR).
    /// </summary>
    public class NotificationManifestTests
    {
        private static readonly XNamespace A = "http://schemas.android.com/apk/res/android";

        private static string LibDir
        {
            get { return Path.Combine(Application.dataPath, "Plugins/Android/Notifications.androidlib"); }
        }

        private static XDocument Manifest()
        {
            return XDocument.Load(Path.Combine(LibDir, "AndroidManifest.xml"));
        }

        [Test]
        public void Manifest_DeclaresTheListenerServiceWithTheBindPermission()
        {
            var service = Manifest().Descendants("service").FirstOrDefault(s => (string)s.Attribute(A + "name") == "com.diyvr.notifications.VrNotificationListener");
            Assert.IsNotNull(service, "service element");
            Assert.AreEqual("android.permission.BIND_NOTIFICATION_LISTENER_SERVICE", (string)service.Attribute(A + "permission"));
            Assert.AreEqual("true", (string)service.Attribute(A + "exported"), "Android needs it exported so the system can bind it");
            var actions = service.Descendants("action").Select(a => (string)a.Attribute(A + "name")).ToList();
            Assert.Contains("android.service.notification.NotificationListenerService", actions);
        }

        [Test]
        public void Manifest_ListsTheAppOnTheDoNotDisturbAccessPage()
        {
            var perms = Manifest().Descendants("uses-permission").Select(p => (string)p.Attribute(A + "name")).ToList();
            Assert.Contains("android.permission.ACCESS_NOTIFICATION_POLICY", perms);
        }

        [Test]
        public void ServiceClassExistsWhereTheManifestSaysAndGradleReadsIt()
        {
            Assert.IsTrue(File.Exists(Path.Combine(LibDir, "java/com/diyvr/notifications/VrNotificationListener.java")));
            Assert.IsTrue(File.Exists(Path.Combine(LibDir, "java/com/diyvr/notifications/DndBridge.java")));
            string gradle = File.ReadAllText(Path.Combine(LibDir, "build.gradle"));
            StringAssert.Contains("manifest.srcFile 'AndroidManifest.xml'", gradle, "own build.gradle needs sourceSets or the manifest is ignored");
            StringAssert.Contains("java.srcDirs = ['java']", gradle);
            StringAssert.Contains("namespace \"com.diyvr.notifications\"", gradle);
        }

        [Test]
        public void ServiceCallsTheMethodsTheSystemNeeds()
        {
            string java = File.ReadAllText(Path.Combine(LibDir, "java/com/diyvr/notifications/VrNotificationListener.java"));
            StringAssert.Contains("extends NotificationListenerService", java);
            StringAssert.Contains("onNotificationPosted", java);
            StringAssert.Contains("onNotificationRemoved", java);
            StringAssert.Contains("requestRebind", java);
        }

        [Test]
        public void Privacy_NoLoggingOrNetworkOrFileWritesInTheNotificationCode()
        {
            string[] java = Directory.GetFiles(Path.Combine(LibDir, "java"), "*.java", SearchOption.AllDirectories);
            string[] cs = Directory.GetFiles(Path.Combine(Application.dataPath, "Scripts/Notifications"), "*.cs");
            Assert.Greater(java.Length, 0);
            Assert.Greater(cs.Length, 0);
            string[] banned = { "android.util.Log", "Log.d(", "Log.i(", "Log.e(", "System.out", "java.net.", "HttpURLConnection", "FileOutputStream", "Debug.Log", "File.Write", "UnityWebRequest", "System.Net" };
            foreach (string path in java.Concat(cs))
            {
                string text = File.ReadAllText(path);
                foreach (string b in banned) StringAssert.DoesNotContain(b, text, Path.GetFileName(path));
            }
        }
    }
}
