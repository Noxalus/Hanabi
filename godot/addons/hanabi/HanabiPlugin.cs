#if TOOLS
using Godot;

namespace HanabiGodot
{
    [Tool]
    public partial class HanabiPlugin : EditorPlugin
    {
        private HanabiImporter importer;

        public override void _EnterTree()
        {
            importer = new HanabiImporter();
            AddImportPlugin(importer);
        }

        public override void _ExitTree()
        {
            RemoveImportPlugin(importer);
            importer = null;
        }
    }
}
#endif
