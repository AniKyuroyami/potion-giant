using UnityEditor;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>Import settings for everything under Assets/Map (the Blender island).</summary>
    public class MapImportSettings : AssetPostprocessor
    {
        public const string MapFolder = "Assets/Map/";
        public const string MapPath = "Assets/Map/IslandMap.fbx";

        public override uint GetVersion() { return 3; }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(MapFolder)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.importBlendShapes = false;
            mi.importVisibility = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.isReadable = true;                 // height bake + MeshColliders on non-uniformly scaled houses
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.generateSecondaryUV = false;
            mi.weldVertices = true;
            mi.importNormals = ModelImporterNormals.Import;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }
    }
}
