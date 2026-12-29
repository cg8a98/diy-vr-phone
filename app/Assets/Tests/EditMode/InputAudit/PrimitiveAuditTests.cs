using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.InputAudit
{
    public class PrimitiveAuditTests
    {
        /// <summary>
        /// 1.26: CreatePrimitive adds a collider whose class can be stripped from the built app. The editor has every
        /// class, so no test saw it. Use DiyVr.Core.SimpleMesh and add the collider you need yourself.
        /// </summary>
        [Test]
        public void NoScriptCallsCreatePrimitive()
        {
            string root = Path.Combine(Application.dataPath, "Scripts");
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
                StringAssert.DoesNotContain("CreatePrimitive(", File.ReadAllText(file), file);
        }
    }
}
