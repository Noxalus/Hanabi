#if TOOLS
using Godot;
using Godot.Collections;
using Hanabi;

namespace HanabiGodot
{
    // Turns .hanabi files into HanabiScript resources, and shows their mistakes in the output panel.
    [Tool]
    public partial class HanabiImporter : EditorImportPlugin
    {
        public override string _GetImporterName() => "hanabi.script";
        public override string _GetVisibleName() => "Hanabi Script";
        public override string[] _GetRecognizedExtensions() => new[] { "hanabi" };
        public override string _GetSaveExtension() => "res";
        public override string _GetResourceType() => "Resource";
        public override float _GetPriority() => 1;
        public override int _GetImportOrder() => 0;
        public override int _GetPresetCount() => 0;
        public override Array<Dictionary> _GetImportOptions(string path, int presetIndex) => new Array<Dictionary>();
        public override bool _GetOptionVisibility(string path, StringName optionName, Dictionary options) => true;

        public override Error _Import(string sourceFile, string savePath, Dictionary options, Array<string> platformVariants, Array<string> genFiles)
        {
            var script = new HanabiScript { Source = FileAccess.GetFileAsString(sourceFile) };
            if (FileAccess.GetOpenError() != Error.Ok) return FileAccess.GetOpenError();
            try
            {
                HanabiProgram.Compile(script.Source);
            }
            catch (HanabiException e)
            {
                GD.PushError($"{sourceFile}:{e.Format(script.Source)}");
            }
            return ResourceSaver.Save(script, $"{savePath}.{_GetSaveExtension()}");
        }
    }
}
#endif
