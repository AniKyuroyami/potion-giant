using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    // Must stay in a file of its own with this name: Unity cannot link saved assets to the class otherwise.
    /// <summary>
    /// File that holds the baked grass chunk meshes of one region as sub-assets. Asks for binary serialization because the
    /// meshes are large; nothing at runtime needs the container itself.
    /// </summary>
    [PreferBinarySerialization]
    public class GrassMeshSet : ScriptableObject
    {
        [Tooltip("Fingerprint of everything the meshes were baked from; same value = no need to bake again.")] public string inputHash = "";
        public Mesh[] meshes = new Mesh[0];
        public Vector3[] centres = new Vector3[0];
        public float[] scales = new float[0];
        public float[] radii = new float[0];
    }
}
