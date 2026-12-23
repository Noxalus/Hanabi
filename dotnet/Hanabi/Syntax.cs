using System.Collections.Generic;

namespace Hanabi
{
    // The syntax tree, as the parser leaves it. The compiler turns it into Expr and Stmt objects.

    internal abstract class Node
    {
        public Loc Loc;
    }

    internal sealed class NumberNode : Node { public double Value; }
    internal sealed class BoolNode : Node { public bool Value; }
    internal sealed class ListNode : Node { public List<Node> Items; }
    internal sealed class VariableNode : Node { public string Name; }
    internal sealed class MemberNode : Node { public string Object, Name; }
    internal sealed class IndexNode : Node { public Node List, Index; }
    internal sealed class UnaryNode : Node { public string Op; public Node Value; }
    internal sealed class BinaryNode : Node { public string Op; public Node Left, Right; }
    internal sealed class TernaryNode : Node { public Node Condition, Then, Else; }
    internal sealed class CallNode : Node { public string Name; public List<Setting> Arguments; }

    // `name: value`, or an argument without a name.
    internal sealed class Setting : Node { public string Name; public Node Value; }

    internal sealed class BlockNode : Node { public List<Node> Body; }
    internal sealed class LetNode : Node { public string Name; public Node Value; }
    internal sealed class AssignNode : Node { public string Name, Op, Ease; public Node Value, Time; }
    internal sealed class FireNode : Node { public List<ChainLink> Chain; public List<Setting> Settings; public BlockNode Body; }
    internal sealed class ChainLink { public CallNode Call; public string Label; }
    internal sealed class PlaceNode : Node { public List<Setting> Settings; }
    internal sealed class WaitNode : Node { public Node Time; }
    internal sealed class WaitUntilNode : Node { public Node Condition; }
    internal sealed class IfNode : Node { public Node Condition; public BlockNode Then, Else; }
    internal sealed class RunNode : Node { public CallNode Call; }
    internal sealed class StartNode : Node { public BlockNode Body; }
    internal sealed class TogetherNode : Node { public BlockNode Body; }
    internal sealed class VanishNode : Node { }
    internal sealed class BreakNode : Node { }

    internal abstract class LoopNode : Node { public string Label; public Node Every; public BlockNode Body; }
    internal sealed class RepeatNode : LoopNode { public Node Count; } // no count: forever
    internal sealed class WhileNode : LoopNode { public Node Condition; }
    internal sealed class ForNode : LoopNode { public Node From, To, Step; } // no To: From is a list

    internal enum DeclKind { Pattern, Bullet, Shape, Def, Let }

    internal sealed class Param : Node
    {
        public string Name;
        public Node Default;
        public Expr CompiledDefault;
    }

    // A top-level declaration. The compiler fills in the last part.
    internal sealed class Decl : Node
    {
        public DeclKind Kind;
        public string Name;
        public List<Param> Params = new List<Param>();
        public List<Setting> Settings;
        public BlockNode Body;
        public Node Value;

        public Scope Scope;
        public PropSetting[] CompiledSettings;
        public Block Block;
        public Expr CompiledValue;
    }
}
