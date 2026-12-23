using UnityEngine;

namespace Hanabi.Unity
{
    /// <summary>A .hanabi file in the project.</summary>
    public sealed class HanabiScript : ScriptableObject
    {
        [SerializeField, HideInInspector] private string source = "";

        private HanabiProgram program;

        /// <summary>The text of the file.</summary>
        public string Source
        {
            get => source;
            internal set => source = value;
        }

        /// <summary>The compiled script. Throws a <see cref="HanabiException"/> if it has a mistake.</summary>
        public HanabiProgram Program
        {
            get
            {
                // The file can be imported again while the game plays.
                if (program == null || program.Source != source) program = HanabiProgram.Compile(source);
                return program;
            }
        }
    }
}
