using System.Collections.Generic;

namespace Hanabi
{
    /// <summary>A compiled script. It doesn't change, so any number of worlds can play it.</summary>
    public sealed class HanabiProgram
    {
        private readonly List<Decl> patterns;
        private readonly List<Decl> constants;
        private readonly Scope globals;

        internal HanabiProgram(string source, List<Decl> patterns, List<Decl> constants, Scope globals)
        {
            Source = source;
            this.patterns = patterns;
            this.constants = constants;
            this.globals = globals;
            Patterns = patterns.ConvertAll(p => p.Name);
        }

        /// <summary>Compiles a script. Throws a <see cref="HanabiException"/> if it has a mistake.</summary>
        public static HanabiProgram Compile(string source) => new Compiler().Compile(source);

        /// <summary>The text it was compiled from.</summary>
        public string Source { get; }

        /// <summary>The names of the patterns, in the order they were written.</summary>
        public IReadOnlyList<string> Patterns { get; }

        internal Decl FindPattern(string name)
        {
            var pattern = name == null
                ? patterns.Find(p => p.Name == "main") ?? patterns[patterns.Count - 1]
                : patterns.Find(p => p.Name == name) ?? throw new HanabiException($"There is no pattern called '{name}'.");
            var required = pattern.Params.Find(p => p.Default == null);
            if (required == null) return pattern;
            throw new HanabiException($"'{pattern.Name}' can't be played on its own: parameter '{required.Name}' has no default value.", required.Loc);
        }

        internal void Prepare(Emitter emitter, Decl pattern)
        {
            emitter.Program = this;
            emitter.Globals = new Env(null, globals.SlotCount);
            for (var i = 0; i < constants.Count; i++) emitter.Globals.Slots[i] = constants[i].CompiledValue.Eval(null, emitter);
            emitter.BodyEnv = new Call(pattern, new Expr[pattern.Params.Count]).Bind(null, emitter);
            emitter.Body = pattern.Block;
        }
    }
}
