using System.Collections.Generic;

namespace Hanabi
{
    // The variables of a block while it runs.
    internal sealed class Env
    {
        public readonly Env Parent;
        public readonly Value[] Slots;

        public Env(Env parent, int slots)
        {
            Parent = parent;
            Slots = new Value[slots];
        }
    }

    // Where a variable is: this many Envs up, or in the constants of the program.
    internal readonly struct Address
    {
        public readonly int Up;
        public readonly int Slot;
        public readonly bool IsGlobal;

        public Address(int up, int slot, bool isGlobal)
        {
            Up = up;
            Slot = slot;
            IsGlobal = isGlobal;
        }

        public Env Owner(Env env, Actor self)
        {
            if (IsGlobal) return self.Globals;
            for (var i = 0; i < Up; i++) env = env.Parent;
            return env;
        }
    }

    // The names that code can see, known while compiling.
    internal sealed class Scope
    {
        private sealed class Layout { public int Count; }

        private enum Kind
        {
            Globals,
            Root, // the parameters of a declaration: nothing around it but the constants
            Nested, // has its own Env inside the one of its parent
            Shared, // adds names to the Env of its parent
            Bullet, // the block of a `fire`, which owns copies of the variables around it
        }

        private readonly Scope parent;
        private readonly Kind kind;
        private readonly Layout layout;
        private readonly List<string> names = new List<string>();
        private readonly Dictionary<string, int> slots = new Dictionary<string, int>();
        private readonly Dictionary<string, int> copied = new Dictionary<string, int>();

        // For a Bullet scope: what to copy when the bullet is fired. Each slot gets the value at an address.
        public readonly List<KeyValuePair<int, Address>> Copies = new List<KeyValuePair<int, Address>>();

        // Labels that are not visible here, for a better error message.
        public HashSet<string> Labels;

        private Scope(Kind kind, Scope parent, string[] names)
        {
            this.kind = kind;
            this.parent = parent;
            layout = kind == Kind.Shared ? parent.layout : new Layout();
            foreach (var n in names) Add(n);
        }

        public static Scope ForGlobals() => new Scope(Kind.Globals, null, new string[0]);
        public static Scope ForDeclaration(Scope globals) => new Scope(Kind.Root, globals, new string[0]);
        public static Scope ForBullet(Scope outer, params string[] names) => new Scope(Kind.Bullet, outer, names);
        public Scope Nested(params string[] names) => new Scope(Kind.Nested, this, names);
        public Scope Shared(params string[] names) => new Scope(Kind.Shared, this, names);

        // Size of the Env. It can still grow until the program is compiled.
        public int SlotCount => layout.Count;

        public bool Declares(string name) => slots.ContainsKey(name);

        public int Add(string name)
        {
            names.Add(name);
            return slots[name] = layout.Count++;
        }

        public bool Has(string name) => slots.ContainsKey(name) || (parent != null && parent.Has(name));

        public bool TryFind(string name, out Address address)
        {
            var up = 0;
            for (var s = this; s != null; s = s.parent)
            {
                if (s.slots.TryGetValue(name, out var slot) || s.copied.TryGetValue(name, out slot))
                {
                    address = new Address(up, slot, s.kind == Kind.Globals);
                    return true;
                }
                if (s.kind == Kind.Bullet)
                {
                    if (!s.parent.TryFind(name, out address) || address.IsGlobal) return address.IsGlobal;
                    slot = s.layout.Count++;
                    s.copied[name] = slot;
                    s.Copies.Add(new KeyValuePair<int, Address>(slot, address));
                    address = new Address(up, slot, false);
                    return true;
                }
                if (s.kind == Kind.Nested) up++;
            }
            address = default;
            return false;
        }

        public IEnumerable<string> All()
        {
            for (var s = this; s != null; s = s.parent)
            {
                foreach (var n in s.names) yield return n;
            }
        }
    }
}
