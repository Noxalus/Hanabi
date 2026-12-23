using Godot;
using Hanabi;

namespace HanabiGodot
{
    /// <summary>A .hanabi file in the project.</summary>
    [Tool, GlobalClass]
    public partial class HanabiScript : Resource
    {
        private HanabiProgram program;

        /// <summary>The text of the file.</summary>
        [Export(PropertyHint.MultilineText)] public string Source { get; set; } = "";

        /// <summary>The compiled script. Throws a <see cref="HanabiException"/> if it has a mistake.</summary>
        public HanabiProgram Program
        {
            get
            {
                if (program == null || program.Source != Source) program = HanabiProgram.Compile(Source);
                return program;
            }
        }

        // Reads the file again if it was saved while the game plays from the editor.
        internal void Refresh()
        {
            if (!OS.HasFeature("editor") || !ResourcePath.EndsWith(".hanabi") || !FileAccess.FileExists(ResourcePath)) return;
            var text = FileAccess.GetFileAsString(ResourcePath);
            if (FileAccess.GetOpenError() == Error.Ok && text != "") Source = text;
        }
    }
}
