using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Hanabi.Unity.Editor
{
    // Turns .hanabi files into HanabiScript assets, and shows their mistakes in the console.
    [ScriptedImporter(1, "hanabi")]
    internal sealed class HanabiImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            var script = ScriptableObject.CreateInstance<HanabiScript>();
            script.Source = File.ReadAllText(context.assetPath);
            context.AddObjectToAsset("script", script);
            context.SetMainObject(script);
            try
            {
                HanabiProgram.Compile(script.Source);
            }
            catch (HanabiException e)
            {
                context.LogImportError($"{context.assetPath}:{e.Format(script.Source)}", script);
            }
        }
    }
}
