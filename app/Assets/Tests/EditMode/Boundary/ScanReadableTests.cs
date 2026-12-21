using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

namespace DiyVr.Tests
{
    /// <summary>
    /// glTFast throws mesh data away after uploading it to the graphics chip unless this define is set. The
    /// boundary and the colliders then cannot read the scan. The other boundary tests use meshes made in code, which are
    /// always readable, so they cannot notice; this one guards the setting itself.
    /// </summary>
    public class ScanReadableTests
    {
        [Test]
        public void AndroidBuild_KeepsScanMeshesReadable()
        {
            string defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
            CollectionAssert.Contains(defines.Split(';'), "GLTFAST_KEEP_MESH_DATA");
        }
    }
}
