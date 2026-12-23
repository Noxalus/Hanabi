using System;
using System.Collections.Generic;
using System.Linq;

namespace Hanabi
{
    // Turns the syntax tree into Expr and Stmt objects. All names are checked here, before anything runs.
    internal sealed class Compiler
    {
        private static readonly string[] Reserved = Props.Names.Concat(ReadingExpr.Names).Concat(new[] { "player", "parent" }).ToArray();

        private static readonly Dictionary<string, double> Constants = new Dictionary<string, double>
        {
            ["up"] = 0, ["right"] = 90, ["down"] = 180, ["left"] = 270,
        };

        private enum Place { Pattern, Bullet, Shape }

        // The loop around a statement, if any.
        private sealed class LoopInfo
        {
            public LoopInfo Outer;
            public bool CanEnd;
        }

        private readonly struct Context
        {
            public readonly Place Place;
            public readonly LoopInfo Loop;

            public Context(Place place, LoopInfo loop = null)
            {
                Place = place;
                Loop = loop;
            }
        }

        private readonly List<Decl> decls = new List<Decl>(); // the prelude first
        private readonly Dictionary<string, Decl> byName = new Dictionary<string, Decl>();
        private readonly Scope globals = Scope.ForGlobals();

        public HanabiProgram Compile(string source)
        {
            foreach (var d in Parser.Parse(Prelude.Source, true)) Declare(d);
            var userDecls = Parser.Parse(source);
            foreach (var d in userDecls)
            {
                if (byName.TryGetValue(d.Name, out var existing) && !existing.Loc.InPrelude)
                {
                    throw Error($"'{d.Name}' is already declared on line {existing.Loc.Line}.", d.Loc);
                }
                CheckName(d.Name, d.Loc);
                Declare(d);
            }

            var constants = userDecls.FindAll(d => d.Kind == DeclKind.Let);
            foreach (var d in constants) // in order, so a constant can only use the ones above it
            {
                d.CompiledValue = Expression(d.Value, globals);
                globals.Add(d.Name);
            }

            var signatures = decls.FindAll(d => d.Kind != DeclKind.Let);
            foreach (var d in signatures)
            {
                d.Scope = Scope.ForDeclaration(globals);
                foreach (var p in d.Params)
                {
                    CheckName(p.Name, p.Loc);
                    if (p.Default != null) p.CompiledDefault = Expression(p.Default, d.Scope);
                    d.Scope.Add(p.Name);
                }
                if (d.Kind != DeclKind.Def) d.Block = new Block { Loc = d.Body.Loc };
            }
            foreach (var d in signatures)
            {
                switch (d.Kind)
                {
                    case DeclKind.Def:
                        d.CompiledValue = Expression(d.Value, d.Scope);
                        break;
                    case DeclKind.Bullet:
                        d.CompiledSettings = PropSettings(d.Settings, d.Scope);
                        FillBlock(d.Block, d.Body, d.Scope.Shared("index", "count"), new Context(Place.Bullet));
                        break;
                    default:
                        FillBlock(d.Block, d.Body, d.Scope, new Context(d.Kind == DeclKind.Shape ? Place.Shape : Place.Pattern));
                        break;
                }
            }

            var patterns = userDecls.FindAll(d => d.Kind == DeclKind.Pattern);
            if (patterns.Count == 0) throw Error("There is no pattern to play. Declare one with 'pattern main { ... }'.", new Loc(1, 1, false));
            return new HanabiProgram(source, patterns, constants, globals);
        }

        // --- names and errors ---

        private static HanabiException Error(string message, Loc loc) => new HanabiException(message, loc);

        private void Declare(Decl d)
        {
            if (byName.TryGetValue(d.Name, out var replaced)) decls[decls.IndexOf(replaced)] = d;
            else decls.Add(d);
            byName[d.Name] = d;
        }

        private static void CheckName(string name, Loc loc)
        {
            if (Array.IndexOf(Reserved, name) >= 0) throw Error($"'{name}' is built in, so it can't be used as a new name.", loc);
        }

        private static string KindName(DeclKind kind) => kind.ToString().ToLowerInvariant();

        private Decl Find(string name, Loc loc, params DeclKind[] kinds)
        {
            var wantsDef = kinds.Contains(DeclKind.Def);
            if (byName.TryGetValue(name, out var d))
            {
                if (kinds.Contains(d.Kind)) return d;
                string usage;
                switch (d.Kind)
                {
                    case DeclKind.Pattern: usage = $"run {name}()"; break;
                    case DeclKind.Bullet: usage = $"fire {name}()"; break;
                    case DeclKind.Shape: usage = $"fire {name}(...)"; break;
                    case DeclKind.Def: usage = $"{name}(...) inside an expression"; break;
                    default: usage = name; break;
                }
                throw Error($"'{name}' is a {(d.Kind == DeclKind.Let ? "constant" : KindName(d.Kind))}. Use it as: {usage}", loc);
            }
            if (!wantsDef && FunctionExpr.All.ContainsKey(name)) throw Error($"'{name}' is a function, so it only works inside an expression.", loc);
            var known = decls.Where(o => kinds.Contains(o.Kind)).Select(o => o.Name);
            if (wantsDef) known = known.Concat(FunctionExpr.All.Keys);
            var what = wantsDef ? "function" : string.Join(" or ", kinds.Select(KindName));
            throw Error($"There is no {what} called '{name}'.{Spelling.Suggest(name, known)}", loc);
        }

        private Call BindCall(Decl target, CallNode node, Scope scope)
        {
            var bound = new Expr[target.Params.Count];
            for (var i = 0; i < node.Arguments.Count; i++)
            {
                var a = node.Arguments[i];
                var n = a.Name == null ? i : target.Params.FindIndex(p => p.Name == a.Name);
                if (n < 0) throw Error($"'{target.Name}' has no parameter '{a.Name}'.{Spelling.Suggest(a.Name, target.Params.Select(p => p.Name))}", a.Loc);
                if (n >= bound.Length)
                {
                    throw Error($"'{target.Name}' takes {bound.Length} argument{(bound.Length == 1 ? "" : "s")}, but got {node.Arguments.Count}.", a.Loc);
                }
                if (bound[n] != null) throw Error($"'{target.Params[n].Name}' is given twice.", a.Loc);
                bound[n] = Expression(a.Value, scope);
            }
            for (var i = 0; i < bound.Length; i++)
            {
                if (bound[i] == null && target.Params[i].Default == null) throw Error($"'{target.Name}' needs a value for '{target.Params[i].Name}'.", node.Loc);
            }
            return new Call(target, bound);
        }

        // --- expressions ---

        private NumberExpr Number(Node node, Scope scope, string what) => node == null ? null : new NumberExpr(Expression(node, scope), what, node.Loc);
        private ConditionExpr Condition(Node node, Scope scope) => new ConditionExpr(Expression(node, scope), node.Loc);

        private Expr Expression(Node node, Scope scope)
        {
            var result = CompileExpression(node, scope);
            result.Loc = node.Loc;
            return result;
        }

        private Expr CompileExpression(Node node, Scope scope)
        {
            switch (node)
            {
                case NumberNode n: return new ConstantExpr(n.Value);
                case BoolNode n: return new ConstantExpr(n.Value);
                case ListNode n:
                {
                    var items = n.Items.Select(i => Expression(i, scope)).ToArray();
                    // A list like [1, 2] is made once, not every time it is used.
                    return items.All(i => i is ConstantExpr) ? new ConstantExpr(items.Select(i => i.Eval(null, null)).ToArray()) : new ListExpr(items);
                }
                case TernaryNode n: return new TernaryExpr(Condition(n.Condition, scope), Expression(n.Then, scope), Expression(n.Else, scope));
                case UnaryNode n when n.Op == "not": return new NotExpr(Condition(n.Value, scope));
                case UnaryNode n when n.Value is NumberNode number: return new ConstantExpr(-number.Value);
                case UnaryNode n: return new NegateExpr(Number(n.Value, scope, "'-'"));
                case IndexNode n: return new IndexExpr(Expression(n.List, scope), Number(n.Index, scope, "A list index"));
                case MemberNode n: return Member(n);
                case VariableNode n: return Variable(n.Name, scope, n.Loc);
                case BinaryNode n when n.Op == "and" || n.Op == "or": return new LogicExpr(Condition(n.Left, scope), Condition(n.Right, scope), n.Op == "and");
                case BinaryNode n: return new BinaryExpr(n.Op, Expression(n.Left, scope), Expression(n.Right, scope), n.Loc);
                case CallNode n: return CallExpression(n, scope);
                default: throw new InvalidOperationException($"Unknown expression {node.GetType().Name}");
            }
        }

        private static Expr Member(MemberNode node)
        {
            if (node.Object == "player")
            {
                if (node.Name == "x") return new ReadingExpr(Reading.PlayerX);
                if (node.Name == "y") return new ReadingExpr(Reading.PlayerY);
                throw Error("The player only has 'player.x' and 'player.y'.", node.Loc);
            }
            if (node.Object != "parent") throw Error("'.' only works on 'player' and 'parent'.", node.Loc);
            if (Props.TryFind(node.Name, out var prop)) return new PropExpr(prop, true);
            throw Error($"There is no property 'parent.{node.Name}'.{Spelling.Suggest(node.Name, Props.Names)}", node.Loc);
        }

        private Expr Variable(string name, Scope scope, Loc loc)
        {
            if (Props.TryFind(name, out var prop)) return new PropExpr(prop, false);
            var reading = Array.IndexOf(ReadingExpr.Names, name);
            if (reading >= 0) return new ReadingExpr((Reading)reading);
            if (scope.TryFind(name, out var address)) return new VariableExpr(address);
            if (Constants.TryGetValue(name, out var constant)) return new ConstantExpr(constant);
            if (name == "player" || name == "parent") throw Error($"Write '{name}.x' or '{name}.y'.", loc);
            if (FunctionExpr.All.ContainsKey(name) || (byName.TryGetValue(name, out var d) && d.Kind == DeclKind.Def))
            {
                throw Error($"'{name}' is a function: call it with parentheses, {name}(...).", loc);
            }
            if (scope.Labels != null && scope.Labels.Contains(name))
            {
                throw Error($"'{name}' is different for each bullet, but 'name: value' settings are shared by the whole volley. Set it in the block instead: {{ ... = ... {name} ... }}", loc);
            }
            throw Error($"Unknown name '{name}'.{Spelling.Suggest(name, scope.All().Concat(Reserved).Concat(Constants.Keys))}", loc);
        }

        private Expr CallExpression(CallNode node, Scope scope)
        {
            var name = node.Name;
            if (byName.ContainsKey(name) || !FunctionExpr.All.TryGetValue(name, out var function))
            {
                var def = Find(name, node.Loc, DeclKind.Def);
                return new DefExpr(def, BindCall(def, node, scope), node.Loc);
            }
            var named = node.Arguments.Find(a => a.Name != null);
            if (named != null) throw Error($"'{name}' doesn't take named arguments.", named.Loc);
            var count = node.Arguments.Count;
            if (count < function.Least || count > function.Most)
            {
                var range = function.Most == int.MaxValue ? $"at least {function.Least}"
                    : function.Least == function.Most ? $"{function.Least}" : $"{function.Least} to {function.Most}";
                throw Error($"'{name}' takes {range} argument{(range == "1" ? "" : "s")}, but got {count}.", node.Loc);
            }
            return new FunctionExpr(function.Function, name, node.Arguments.Select(a => Expression(a.Value, scope)).ToArray());
        }

        // --- statements ---

        private Block CompileBlock(BlockNode node, Scope scope, Context context)
        {
            var block = new Block { Loc = node.Loc };
            FillBlock(block, node, scope, context);
            return block;
        }

        private void FillBlock(Block block, BlockNode node, Scope scope, Context context)
        {
            var own = node.Body.Exists(s => s is LetNode) ? scope.Nested() : null;
            block.Fill(node.Body.Select(s => Statement(s, own ?? scope, own, context)).ToArray(), own);
        }

        // Properties set with ':' on a fire statement or a bullet declaration.
        private PropSetting[] PropSettings(List<Setting> settings, Scope scope) => settings.Select(s =>
        {
            if (!Props.TryFind(s.Name, out var prop)) throw Error($"Bullets have no property '{s.Name}'.{Spelling.Suggest(s.Name, Props.Names)}", s.Loc);
            return new PropSetting { Prop = prop, Loc = s.Loc, Value = Expression(s.Value, scope) };
        }).ToArray();

        // `own` is the scope of the block that the statement is in. Only a block with a `let` has one.
        private Stmt Statement(Node node, Scope scope, Scope own, Context context)
        {
            var result = CompileStatement(node, scope, own, context);
            result.Loc = node.Loc;
            return result;
        }

        private Stmt CompileStatement(Node node, Scope scope, Scope own, Context context)
        {
            switch (node)
            {
                case LetNode n:
                {
                    CheckName(n.Name, n.Loc);
                    var value = Expression(n.Value, scope);
                    if (own.Declares(n.Name)) throw Error($"'{n.Name}' already exists here. To change it, drop the 'let'.", n.Loc);
                    return new LetStmt(own.Add(n.Name), value);
                }
                case AssignNode n:
                    return Assign(n, scope, context);
                case FireNode n:
                    NotInShape("fire", n, context);
                    return Fire(n, scope);
                case PlaceNode n:
                    if (context.Place != Place.Shape) throw Error($"'place' can't be used inside a {context.Place.ToString().ToLowerInvariant()}.", n.Loc);
                    return new PlaceStmt(n.Settings.Select(s =>
                    {
                        var i = Array.IndexOf(PlaceStmt.Names, s.Name);
                        if (i < 0) throw Error($"'place' has no '{s.Name}'. It takes {string.Join(", ", PlaceStmt.Names)}.{Spelling.Suggest(s.Name, PlaceStmt.Names)}", s.Loc);
                        return new KeyValuePair<int, NumberExpr>(i, Number(s.Value, scope, $"'{s.Name}'"));
                    }).ToArray());
                case WaitNode n:
                    NotInShape("wait", n, context);
                    return new WaitStmt(Number(n.Time, scope, "'wait'"));
                case WaitUntilNode n:
                    NotInShape("wait", n, context);
                    return new WaitUntilStmt(Condition(n.Condition, scope));
                case LoopNode n:
                    return Loop(n, scope, context);
                case IfNode n:
                    return new IfStmt(Condition(n.Condition, scope), CompileBlock(n.Then, scope, context), n.Else == null ? null : CompileBlock(n.Else, scope, context));
                case RunNode n:
                {
                    NotInShape("run", n, context);
                    var pattern = Find(n.Call.Name, n.Call.Loc, DeclKind.Pattern);
                    return new RunStmt(pattern, BindCall(pattern, n.Call, scope));
                }
                case StartNode n:
                    NotInShape("start", n, context);
                    return new StartStmt(CompileBlock(n.Body, scope, new Context(context.Place)));
                case TogetherNode n:
                    NotInShape("together", n, context);
                    return new TogetherStmt(n.Body.Body.Select(s =>
                    {
                        if (s is LetNode) throw Error("The statements in 'together' all start at once, so a 'let' has to go above it.", s.Loc);
                        return CompileBlock(new BlockNode { Body = new List<Node> { s }, Loc = s.Loc }, scope, new Context(context.Place));
                    }).ToArray());
                case VanishNode n:
                    NotInShape("vanish", n, context);
                    for (var l = context.Loop; l != null; l = l.Outer) l.CanEnd = true;
                    return new SignalStmt(Signal.Vanish);
                case BreakNode n:
                    if (context.Loop == null) throw Error("'break' only works inside a loop.", n.Loc);
                    context.Loop.CanEnd = true;
                    return new SignalStmt(Signal.Break);
                default:
                    throw new InvalidOperationException($"Unknown statement {node.GetType().Name}");
            }
        }

        private static void NotInShape(string what, Node node, Context context)
        {
            if (context.Place == Place.Shape) throw Error($"'{what}' can't be used inside a shape. A shape is placed in an instant.", node.Loc);
        }

        private Stmt Loop(LoopNode node, Scope scope, Context context)
        {
            if (node.Every != null && context.Place == Place.Shape) throw Error("'every' can't be used inside a shape. A shape is placed in an instant.", node.Loc);
            var loop = new LoopStmt { Every = Number(node.Every, scope, "'every'") };
            if (node.Label != null)
            {
                CheckName(node.Label, node.Loc);
                loop.Scope = scope.Nested(node.Label);
            }
            var info = new LoopInfo { Outer = context.Loop };
            loop.Body = CompileBlock(node.Body, loop.Scope ?? scope, new Context(context.Place, info));
            loop.Sync = loop.Body.Sync && loop.Every == null;
            switch (node)
            {
                case RepeatNode n:
                    if (n.Count == null && loop.Sync && !info.CanEnd)
                    {
                        throw Error("This loop never waits, so it would freeze. Add 'every 5' after 'loop', or a 'wait' inside.", n.Loc);
                    }
                    loop.Count = Number(n.Count, scope, "'repeat'");
                    break;
                case WhileNode n:
                    loop.While = Condition(n.Condition, scope);
                    break;
                case ForNode n when n.To != null:
                    loop.From = Number(n.From, scope, "'for'");
                    loop.To = Number(n.To, scope, "'for'");
                    loop.By = Number(n.Step, scope, "'step'");
                    break;
                case ForNode n:
                    loop.List = Expression(n.From, scope);
                    break;
            }
            return loop;
        }

        private Stmt Assign(AssignNode node, Scope scope, Context context)
        {
            var name = node.Name;
            var loc = node.Loc;
            var result = new AssignStmt { Name = name };
            var isProp = Props.TryFind(name, out var prop);
            if (context.Place == Place.Shape && isProp) throw Error($"A shape can't change '{name}'. Use 'place' to position bullets.", loc);
            if (context.Place == Place.Shape && node.Time != null) throw Error("'over' can't be used inside a shape. A shape is placed in an instant.", loc);
            if (isProp) result.Prop = prop;
            else
            {
                if (Array.IndexOf(Reserved, name) >= 0) throw Error($"'{name}' can be read but not changed.", loc);
                if (!scope.TryFind(name, out result.Address))
                {
                    var suggestion = Spelling.Suggest(name, scope.All().Concat(Props.Names));
                    throw Error($"Unknown name '{name}'.{(suggestion != "" ? suggestion : $" To create it, write 'let {name} = ...'.")}", loc);
                }
                if (result.Address.IsGlobal) throw Error($"'{name}' is a constant. Copy it into a local 'let' to change it.", loc);
            }

            result.Read = Variable(name, scope, loc);
            result.Value = Expression(node.Value, scope);
            if (node.Op != null) result.Value = new BinaryExpr(node.Op, result.Read, result.Value, loc);
            if (node.Time == null) return result;

            if (isProp && prop == Prop.Type) throw Error("'type' can't change gradually. Drop the 'over'.", loc);
            result.Time = Number(node.Time, scope, "'over'");
            result.Ease = (Easing)Enum.Parse(typeof(Easing), node.Ease, true);
            // `dir = x over t` takes the short way round; `dir += x over t` turns by exactly x.
            result.TakeShortestTurn = isProp && prop == Prop.Dir && node.Op == null;
            return result;
        }

        private Stmt Fire(FireNode node, Scope scope)
        {
            var fire = new FireStmt();
            var inner = scope;
            var labels = new HashSet<string> { "index", "count" };
            var shapes = new List<ShapeLink>();
            for (var i = 0; i < node.Chain.Count; i++)
            {
                var link = node.Chain[i];
                var loc = link.Call.Loc;
                var decl = Find(link.Call.Name, loc, DeclKind.Shape, DeclKind.Bullet);
                if (decl.Kind == DeclKind.Bullet)
                {
                    if (i < node.Chain.Count - 1) throw Error($"'{decl.Name}' is a bullet, so it has to come last in the 'of' chain.", loc);
                    if (link.Label != null) throw Error("'as' only works on shapes. Bullets can read 'index' and 'count'.", loc);
                    fire.Bullet = decl;
                    fire.BulletCallScope = inner.Nested("index", "count");
                    fire.BulletCall = BindCall(decl, link.Call, fire.BulletCallScope);
                    continue;
                }
                var shape = new ShapeLink { Shape = decl, Call = BindCall(decl, link.Call, inner), Loc = loc };
                shapes.Add(shape);
                if (link.Label == null) continue;
                CheckName(link.Label, loc);
                labels.Add(link.Label);
                inner = shape.LabelScope = inner.Nested(link.Label);
            }
            if (fire.Bullet != null && node.Body != null) throw Error($"'{fire.Bullet.Name}' already has a body, so this 'fire' can't add a block.", node.Body.Loc);

            var volleyScope = scope.Shared();
            volleyScope.Labels = labels;
            fire.Settings = PropSettings(node.Settings, volleyScope);
            fire.Shapes = shapes.ToArray();
            if (node.Body != null)
            {
                fire.BodyScope = Scope.ForBullet(inner, "index", "count");
                fire.Body = CompileBlock(node.Body, fire.BodyScope, new Context(Place.Bullet));
            }
            return fire;
        }
    }
}
