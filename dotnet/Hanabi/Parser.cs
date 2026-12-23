using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace Hanabi
{
    // Recursive descent parser. Line breaks carry no meaning: every statement starts
    // with a keyword or with `name =`, so statements never need a separator.
    internal sealed class Parser
    {
        // Code nested deeper than this could overflow the stack, which would close the game.
        private const int MaxDepth = 100;

        private readonly List<Token> tokens;
        private int pos;
        private int depth;

        private Parser(List<Token> tokens)
        {
            this.tokens = tokens;
        }

        public static List<Decl> Parse(string source, bool isPrelude = false) => new Parser(Lexer.Tokenize(source, isPrelude)).Declarations();

        private Token Peek(int n = 0) => tokens[Math.Min(pos + n, tokens.Count - 1)];
        private Token Next() => tokens[pos < tokens.Count - 1 ? pos++ : pos];

        private HanabiException Error(string message) => Error(message, Peek());
        private static HanabiException Error(string message, Token t) => new HanabiException(message, t.Loc);

        private bool Is(string value, int n = 0)
        {
            var t = Peek(n);
            return (t.Type == TokenType.Operator || t.Type == TokenType.Keyword) && t.Text == value;
        }

        private bool Accept(string value)
        {
            if (!Is(value)) return false;
            Next();
            return true;
        }

        private Token Expect(string value, string where)
        {
            if (!Is(value)) throw Error($"Expected '{value}' {where}, found {Peek()}.");
            return Next();
        }

        private Token Name(string what)
        {
            var t = Peek();
            if (t.Type == TokenType.Name) return Next();
            throw Error(t.Type == TokenType.Keyword ? $"'{t.Text}' is a keyword, so it can't be {what}." : $"Expected {what}, found {t}.");
        }

        private void Enter()
        {
            if (++depth > MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw Error("This is nested too deeply.");
        }

        // --- expressions, loosest binding first ---

        private Node Expression()
        {
            Enter();
            var result = Or();
            var q = Peek();
            if (Accept("?"))
            {
                var then = Expression();
                Expect(":", "between the two results of '?'");
                result = new TernaryNode { Condition = result, Then = then, Else = Expression(), Loc = q.Loc };
            }
            depth--;
            return result;
        }

        private static readonly string[] OrOps = { "or" };
        private static readonly string[] AndOps = { "and" };
        private static readonly string[] ComparisonOps = { "==", "!=", "<=", ">=", "<", ">" };
        private static readonly string[] SumOps = { "+", "-", "~" };
        private static readonly string[] TermOps = { "*", "/", "%" };

        private Node Or() => Binary(OrOps, And);
        private Node And() => Binary(AndOps, Not);
        private Node Comparison() => Binary(ComparisonOps, Sum);
        private Node Sum() => Binary(SumOps, Term);
        private Node Term() => Binary(TermOps, Unary);

        private Node Binary(string[] operators, Func<Node> operand)
        {
            var left = operand();
            var length = 0;
            while (Array.Exists(operators, o => Is(o)))
            {
                if (++length > MaxDepth) throw Error("This expression is too long. Split it with 'let'.");
                var t = Next();
                left = new BinaryNode { Op = t.Text, Left = left, Right = operand(), Loc = t.Loc };
            }
            return left;
        }

        private Node Not() => Prefix("not", Not, Comparison);
        private Node Unary() => Prefix("-", Unary, Postfix);

        private Node Prefix(string op, Func<Node> self, Func<Node> operand)
        {
            var t = Peek();
            if (!Accept(op)) return operand();
            Enter();
            var result = new UnaryNode { Op = op, Value = self(), Loc = t.Loc };
            depth--;
            return result;
        }

        private Node Postfix()
        {
            var value = Primary();
            var length = 0;
            while (Is("["))
            {
                if (++length > MaxDepth) throw Error("This is nested too deeply.");
                var t = Next();
                var index = Expression();
                Expect("]", "after the index");
                value = new IndexNode { List = value, Index = index, Loc = t.Loc };
            }
            return value;
        }

        private Node Primary()
        {
            var t = Peek();
            if (t.Type == TokenType.Number)
            {
                Next();
                return new NumberNode { Value = t.Number, Loc = t.Loc };
            }
            if (Accept("true")) return new BoolNode { Value = true, Loc = t.Loc };
            if (Accept("false")) return new BoolNode { Value = false, Loc = t.Loc };
            if (Accept("("))
            {
                var inner = Expression();
                Expect(")", "to close '('");
                return inner;
            }
            if (Accept("["))
            {
                var items = new List<Node>();
                while (!Is("]"))
                {
                    items.Add(Expression());
                    if (!Accept(",")) break;
                }
                Expect("]", "to close the list");
                if (items.Count == 0) throw Error("A list needs at least one item.", t);
                return new ListNode { Items = items, Loc = t.Loc };
            }
            if (t.Type == TokenType.Name)
            {
                Next();
                if (Is("(")) return new CallNode { Name = t.Text, Arguments = Arguments(), Loc = t.Loc };
                if (Accept(".")) return new MemberNode { Object = t.Text, Name = Name("a property name").Text, Loc = t.Loc };
                return new VariableNode { Name = t.Text, Loc = t.Loc };
            }
            throw Error($"Expected a value, found {t}.");
        }

        // Positional arguments first, then `name: value` ones.
        private List<Setting> Arguments()
        {
            Expect("(", "before the arguments");
            var list = new List<Setting>();
            while (!Is(")"))
            {
                var t = Peek();
                if (t.Type == TokenType.Name && Is(":", 1))
                {
                    Next();
                    Next();
                    list.Add(new Setting { Name = t.Text, Value = Expression(), Loc = t.Loc });
                }
                else
                {
                    if (list.Exists(a => a.Name != null)) throw Error("Unnamed arguments have to come before named ones.");
                    list.Add(new Setting { Value = Expression(), Loc = t.Loc });
                }
                if (!Accept(",")) break;
            }
            Expect(")", "to close the arguments");
            return list;
        }

        // --- pieces shared by statements and declarations ---

        private List<Param> Params()
        {
            var list = new List<Param>();
            if (!Accept("(")) return list;
            while (!Is(")"))
            {
                var t = Name("a parameter name");
                if (list.Exists(p => p.Name == t.Text)) throw Error($"Parameter '{t.Text}' is listed twice.", t);
                list.Add(new Param { Name = t.Text, Default = Accept("=") ? Expression() : null, Loc = t.Loc });
                if (!Accept(",")) break;
            }
            Expect(")", "to close the parameters");
            return list;
        }

        // `dir: aim speed: 3, type: 2`. Commas are optional.
        private List<Setting> Settings()
        {
            var list = new List<Setting>();
            while (Peek().Type == TokenType.Name && Is(":", 1))
            {
                var t = Next();
                Next();
                if (list.Exists(c => c.Name == t.Text)) throw Error($"'{t.Text}' is given twice.", t);
                list.Add(new Setting { Name = t.Text, Value = Expression(), Loc = t.Loc });
                Accept(",");
            }
            return list;
        }

        private BlockNode Block(string where)
        {
            var open = Expect("{", where);
            var body = new List<Node>();
            while (!Is("}"))
            {
                if (Peek().Type == TokenType.End) throw Error("This '{' is never closed.", open);
                if (Accept(";")) continue;
                body.Add(Statement());
            }
            Next();
            return new BlockNode { Body = body, Loc = open.Loc };
        }

        private CallNode Invocation(string what)
        {
            var t = Name(what);
            if (!Is("(")) throw Error($"Expected '(' after '{t.Text}'. {char.ToUpperInvariant(what[0])}{what.Substring(1)} is always written with parentheses: {t.Text}().");
            return new CallNode { Name = t.Text, Arguments = Arguments(), Loc = t.Loc };
        }

        private string Label() => Accept("as") ? Name("a variable name after 'as'").Text : null;
        private Node Every() => Accept("every") ? Expression() : null;

        // What tokens `from` to `to` look like in the source, on one line and without comments.
        private string Written(int from, int to)
        {
            var text = new StringBuilder();
            for (var i = from; i < to; i++)
            {
                var t = tokens[i];
                if (i > from && (t.Loc.Line != tokens[i - 1].Loc.Line || t.Loc.Column != tokens[i - 1].Loc.Column + tokens[i - 1].Raw.Length)) text.Append(' ');
                text.Append(t.Raw);
            }
            return text.ToString();
        }

        private static string WithoutComma(string text) => text.EndsWith(",", StringComparison.Ordinal) ? text.Substring(0, text.Length - 1) : text;
        private bool OnSameLine() => Peek().Loc.Line == tokens[pos - 1].Loc.Line;

        // --- statements ---

        private List<ChainLink> Chain()
        {
            var list = new List<ChainLink>();
            do list.Add(new ChainLink { Call = Invocation("a shape or bullet"), Label = Label() });
            while (Accept("of"));
            return list;
        }

        private FireNode Fire()
        {
            var start = pos;
            var links = Peek().Type == TokenType.Name && !Is(":", 1) && !IsAssignment(Peek(1)) ? Chain() : new List<ChainLink>();
            var middle = pos;
            var list = Settings();
            if (list.Count > 0 && (Is("of") || (Peek().Type == TokenType.Name && Is("(", 1) && OnSameLine()))) // fire dir: up of Shell()
            {
                var wrong = Peek();
                var settings = WithoutComma(Written(middle, pos));
                var before = links.Count > 0 ? $"{Written(start, middle)} of " : "";
                Accept("of");
                var late = pos;
                Chain();
                throw Error($"Shapes and bullets go before the settings: fire {before}{Written(late, pos)} {settings}", wrong);
            }
            if (!Is("{")) return new FireNode { Chain = links, Settings = list };
            var end = pos;
            var body = Block("");
            if (Peek().Type == TokenType.Name && Is(":", 1) && OnSameLine()) // fire ring(3) { ... } speed: 2
            {
                var wrong = Peek();
                var late = pos;
                Settings();
                throw Error($"The settings go before the block: {Written(start - 1, end)} {WithoutComma(Written(late, pos))} {{ ... }}", wrong);
            }
            return new FireNode { Chain = links, Settings = list, Body = body };
        }

        private Node Statement()
        {
            Enter();
            var t = Peek();
            Node result;
            if (t.Type == TokenType.Name) result = Assignment();
            else if (t.Type == TokenType.Keyword) result = KeywordStatement(Next());
            else throw Error($"Expected a statement, found {t}.");
            result.Loc = result.Loc.Line == 0 ? t.Loc : result.Loc;
            depth--;
            return result;
        }

        private Node KeywordStatement(Token t)
        {
            switch (t.Text)
            {
                case "let":
                {
                    var n = Name("a variable name");
                    Expect("=", $"after 'let {n.Text}'");
                    return new LetNode { Name = n.Text, Value = Expression(), Loc = n.Loc };
                }
                case "fire":
                    return Fire();
                case "place":
                    return new PlaceNode { Settings = Settings() };
                case "wait":
                    if (Accept("until")) return new WaitUntilNode { Condition = Expression() };
                    return new WaitNode { Time = Expression() };
                case "repeat":
                {
                    var count = Expression();
                    return new RepeatNode { Count = count, Label = Label(), Every = Every(), Body = Block("to start the 'repeat' block") };
                }
                case "loop":
                    return new RepeatNode { Label = Label(), Every = Every(), Body = Block("to start the 'loop' block") };
                case "while":
                {
                    var condition = Expression();
                    return new WhileNode { Condition = condition, Every = Every(), Body = Block("to start the 'while' block") };
                }
                case "for":
                {
                    var n = Name("a variable name after 'for'").Text;
                    Expect("in", $"after 'for {n}'");
                    var from = Expression();
                    var to = Accept("..") ? Expression() : null;
                    // 'step' is only special here, so shapes can have a parameter called step.
                    Node step = null;
                    if (to != null && Peek().Type == TokenType.Name && Peek().Text == "step")
                    {
                        Next();
                        step = Expression();
                    }
                    return new ForNode { Label = n, From = from, To = to, Step = step, Every = Every(), Body = Block("to start the 'for' block") };
                }
                case "if":
                {
                    var condition = Expression();
                    var then = Block("to start the 'if' block");
                    BlockNode other = null;
                    if (Accept("else")) other = Is("if") ? new BlockNode { Loc = Peek().Loc, Body = new List<Node> { Statement() } } : Block("after 'else'");
                    return new IfNode { Condition = condition, Then = then, Else = other };
                }
                case "run":
                    return new RunNode { Call = Invocation("a pattern") };
                case "start":
                    if (Is("{")) return new StartNode { Body = Block("") };
                    if (Is("loop") || Is("repeat") || Is("while") || Is("for")) return new StartNode { Body = new BlockNode { Body = new List<Node> { Statement() }, Loc = t.Loc } };
                    return new StartNode { Body = new BlockNode { Body = new List<Node> { new RunNode { Call = Invocation("a pattern"), Loc = t.Loc } }, Loc = t.Loc } };
                case "together":
                    return new TogetherNode { Body = Block("after 'together'") };
                case "vanish":
                    return new VanishNode();
                case "break":
                    return new BreakNode();
                case "pattern":
                case "bullet":
                case "shape":
                case "def":
                    throw Error($"'{t.Text}' can only be declared at the top level. Is a '}}' missing above?", t);
                default:
                    throw Error($"A statement can't start with '{t.Text}'.", t);
            }
        }

        private static bool IsAssignment(Token t) =>
            t.Type == TokenType.Operator && (t.Text == "=" || t.Text == "+=" || t.Text == "-=" || t.Text == "*=" || t.Text == "/=");

        private Node Assignment()
        {
            var t = Next();
            var op = Peek();
            if (!IsAssignment(op))
            {
                if (Is("(")) throw Error($"To use '{t.Text}(...)', put 'run', 'start' or 'fire' in front of it.", t);
                if (Is(":")) throw Error($"To change '{t.Text}', write '{t.Text} = ...'. The ':' form belongs to 'fire'.", op);
                throw Error($"Expected '=' after '{t.Text}', found {op}.");
            }
            Next();
            var result = new AssignNode { Name = t.Text, Op = op.Text == "=" ? null : op.Text.Substring(0, 1), Value = Expression(), Loc = t.Loc };
            if (!Accept("over")) return result;
            result.Time = Expression();
            result.Ease = "linear";
            if (!Accept("ease")) return result;
            var ease = Accept("in") ? tokens[pos - 1] : Name("an easing name");
            if (ease.Text != "linear" && ease.Text != "in" && ease.Text != "out" && ease.Text != "inout")
            {
                throw Error($"Unknown easing '{ease.Text}'. Use linear, in, out or inout.", ease);
            }
            result.Ease = ease.Text;
            return result;
        }

        // --- top level ---

        private List<Decl> Declarations()
        {
            var decls = new List<Decl>();
            while (Peek().Type != TokenType.End)
            {
                if (Accept(";")) continue;
                var t = Next();
                if (!TryKind(t, out var kind)) throw Error($"Expected 'pattern', 'bullet', 'shape', 'def' or 'let' at the top level, found {t}.", t);
                var n = Name($"a name for this {t.Text}");
                var decl = new Decl { Kind = kind, Name = n.Text, Loc = n.Loc };
                if (kind == DeclKind.Let)
                {
                    Expect("=", $"after 'let {n.Text}'");
                    decl.Value = Expression();
                }
                else
                {
                    decl.Params = Params();
                    if (kind == DeclKind.Def)
                    {
                        Expect("=", $"before the body of '{n.Text}'");
                        decl.Value = Expression();
                    }
                    else
                    {
                        if (kind == DeclKind.Bullet) decl.Settings = Settings();
                        if (kind == DeclKind.Bullet && !Is("{")) decl.Body = new BlockNode { Body = new List<Node>(), Loc = decl.Loc };
                        else decl.Body = Block($"to start the body of '{n.Text}'");
                    }
                }
                decls.Add(decl);
            }
            return decls;
        }

        private static bool TryKind(Token t, out DeclKind kind)
        {
            kind = default;
            if (t.Type != TokenType.Keyword) return false;
            switch (t.Text)
            {
                case "pattern": kind = DeclKind.Pattern; return true;
                case "bullet": kind = DeclKind.Bullet; return true;
                case "shape": kind = DeclKind.Shape; return true;
                case "def": kind = DeclKind.Def; return true;
                case "let": kind = DeclKind.Let; return true;
                default: return false;
            }
        }
    }
}
