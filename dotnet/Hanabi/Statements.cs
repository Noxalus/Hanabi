using System;

namespace Hanabi
{
    // A compiled statement. One that can't wait has Sync set and only needs Run.
    // The others are advanced by a ScriptThread, which remembers where they were.
    internal abstract class Stmt
    {
        public Loc Loc;
        public bool Sync = true;

        public virtual Signal Run(Env env, Actor self) => throw new InvalidOperationException();
        public virtual Step Advance(ScriptThread thread, ref StackEntry at, Actor self) => throw new InvalidOperationException();

        protected static Step Finish(ScriptThread thread, Signal signal = Signal.None)
        {
            thread.Signal = signal;
            return Step.Pop;
        }
    }

    internal sealed class Block : Stmt
    {
        private Stmt[] body;
        private Scope scope; // null if the block has no variables of its own

        public void Fill(Stmt[] body, Scope scope)
        {
            this.body = body;
            this.scope = scope;
            Sync = Array.TrueForAll(body, s => s.Sync);
        }

        public override Signal Run(Env env, Actor self)
        {
            if (scope != null) env = new Env(env, scope.SlotCount);
            foreach (var s in body)
            {
                var signal = s.Run(env, self);
                if (signal != Signal.None) return signal;
            }
            return Signal.None;
        }

        public override Step Advance(ScriptThread thread, ref StackEntry at, Actor self)
        {
            // Position is 0 at first, then 1 + the number of statements that were started.
            if (at.Position == 0)
            {
                if (scope != null) at.Env = new Env(at.Env, scope.SlotCount);
                at.Position = 1;
            }
            else if (thread.Signal != Signal.None) return Step.Pop;

            while (at.Position <= body.Length)
            {
                var s = body[at.Position++ - 1];
                if (!s.Sync)
                {
                    thread.Push(s, at.Env);
                    return Step.Continue;
                }
                var signal = s.Run(at.Env, self);
                if (signal != Signal.None) return Finish(thread, signal);
            }
            return Finish(thread);
        }
    }

    internal sealed class LetStmt : Stmt
    {
        private readonly int slot;
        private readonly Expr value;

        public LetStmt(int slot, Expr value)
        {
            this.slot = slot;
            this.value = value;
        }

        public override Signal Run(Env env, Actor self)
        {
            env.Slots[slot] = value.Eval(env, self);
            return Signal.None;
        }
    }

    // Changes a property, or a variable, at once or over some time.
    internal sealed class AssignStmt : Stmt
    {
        public string Name;
        public Prop? Prop;
        public Address Address;
        public Expr Read, Value;
        public NumberExpr Time; // null: at once
        public Easing Ease;
        public bool TakeShortestTurn;

        public override Signal Run(Env env, Actor self)
        {
            var target = Prop == null ? Address.Owner(env, self) : null;
            var key = Prop == null ? Address.Slot : (int)Prop.Value;
            if (Time == null)
            {
                var value = Value.Eval(env, self);
                self.CancelTween(target, key);
                if (Prop != null) Props.Set(self, Prop.Value, value, Loc);
                else target.Slots[key] = value;
                return Signal.None;
            }

            var from = Read.Eval(env, self);
            var to = Value.Eval(env, self);
            if (!from.IsNumber) throw new HanabiException($"'{Name}' is a {from.TypeName}, so it can't change gradually. Drop the 'over'.", Loc);
            if (!to.IsNumber) throw new HanabiException($"'{Name}' is a number, but its new value is a {to.TypeName}.", Loc);
            self.AddTween(new Tween
            {
                Target = target,
                Key = key,
                From = from.Number,
                To = TakeShortestTurn ? from.Number + Angles.ShortestTurn(from.Number, to.Number) : to.Number,
                Time = Math.Max(1, Time.Get(env, self)),
                Ease = Ease,
                Loc = Loc,
            });
            return Signal.None;
        }
    }

    internal sealed class SignalStmt : Stmt
    {
        private readonly Signal signal;
        public SignalStmt(Signal signal) => this.signal = signal;
        public override Signal Run(Env env, Actor self) => signal;
    }

    internal sealed class WaitStmt : Stmt
    {
        private readonly NumberExpr time;

        public WaitStmt(NumberExpr time)
        {
            this.time = time;
            Sync = false;
        }

        public override Step Advance(ScriptThread thread, ref StackEntry at, Actor self)
        {
            if (at.Position++ > 0) return Finish(thread);
            thread.WaitTime = time.Get(at.Env, self);
            return thread.WaitTime > 0 ? Step.Wait : Finish(thread);
        }
    }

    internal sealed class WaitUntilStmt : Stmt
    {
        private readonly ConditionExpr condition;

        public WaitUntilStmt(ConditionExpr condition)
        {
            this.condition = condition;
            Sync = false;
        }

        public override Step Advance(ScriptThread thread, ref StackEntry at, Actor self)
        {
            if (condition.Get(at.Env, self)) return Finish(thread);
            thread.WaitTime = 1;
            return Step.Wait;
        }
    }

    internal sealed class IfStmt : Stmt
    {
        private readonly ConditionExpr condition;
        private readonly Block then, other;

        public IfStmt(ConditionExpr condition, Block then, Block other)
        {
            this.condition = condition;
            this.then = then;
            this.other = other;
            Sync = then.Sync && (other == null || other.Sync);
        }

        public override Signal Run(Env env, Actor self) =>
            condition.Get(env, self) ? then.Run(env, self) : other?.Run(env, self) ?? Signal.None;

        public override Step Advance(ScriptThread thread, ref StackEntry at, Actor self)
        {
            if (at.Position++ > 0) return Step.Pop; // passes on the signal of the branch
            var branch = condition.Get(at.Env, self) ? then : other;
            if (branch == null) return Finish(thread);
            thread.Push(branch, at.Env);
            return Step.Continue;
        }
    }

    internal sealed class RunStmt : Stmt
    {
        private readonly Decl pattern;
        private readonly Call call;

        public RunStmt(Decl pattern, Call call)
        {
            this.pattern = pattern;
            this.call = call;
            Sync = false;
        }

        public override Step Advance(ScriptThread thread, ref StackEntry at, Actor self)
        {
            if (at.Position++ > 0) return Step.Pop;
            self.World.Burn(Loc);
            thread.Push(pattern.Block, call.Bind(at.Env, self));
            return Step.Continue;
        }
    }

    internal sealed class StartStmt : Stmt
    {
        private readonly Block body;
        public StartStmt(Block body) => this.body = body;

        public override Signal Run(Env env, Actor self)
        {
            self.StartThread(body, env);
            return Signal.None;
        }
    }

    internal sealed class TogetherStmt : Stmt
    {
        private readonly Block[] parts;

        public TogetherStmt(Block[] parts)
        {
            this.parts = parts;
            Sync = false;
        }

        public override Step Advance(ScriptThread thread, ref StackEntry at, Actor self)
        {
            if (at.Position++ > 0 || parts.Length == 0) return Finish(thread);
            thread.JoinWake = 0;
            foreach (var part in parts)
            {
                thread.Pending++;
                self.StartThread(part, at.Env, thread);
            }
            return Step.Join;
        }
    }

    internal struct LoopState
    {
        public double Round, From, End, By;
        public Value[] List;
    }

    // repeat, loop, while and for.
    internal sealed class LoopStmt : Stmt
    {
        public Scope Scope; // holds the counter. Null without one
        public Block Body;
        public NumberExpr Every;

        // Which ones are set tells the kind of loop. None: forever.
        public NumberExpr Count;
        public ConditionExpr While;
        public NumberExpr From, To, By;
        public Expr List;

        // Gets the loop ready for its next round. False when it is over.
        private bool Next(ref LoopState loop, bool isFirst, Env env, Actor self, out Env inner)
        {
            inner = env;
            if (isFirst) Begin(ref loop, env, self);
            else loop.Round++;

            Value counter = loop.Round;
            if (While != null)
            {
                if (!While.Get(env, self)) return false;
            }
            else if (List != null)
            {
                if (loop.Round >= loop.List.Length) return false;
                counter = loop.List[(int)loop.Round];
            }
            else if (From != null)
            {
                var v = loop.From + loop.Round * loop.By;
                if (loop.By > 0 ? v >= loop.End - 1e-9 : v <= loop.End + 1e-9) return false;
                counter = v;
            }
            else if (loop.Round >= loop.End) return false;

            self.World.Burn(Loc);
            if (Scope == null) return true;
            inner = new Env(env, Scope.SlotCount); // a new one each round, because `start` can hold on to it
            inner.Slots[0] = counter;
            return true;
        }

        private void Begin(ref LoopState loop, Env env, Actor self)
        {
            loop.Round = 0;
            if (List != null)
            {
                var value = List.Eval(env, self);
                loop.List = value.List ?? throw new HanabiException($"'for' needs a range like 0..10 or a list, but got a {value.TypeName}.", Loc);
            }
            else if (From != null)
            {
                loop.From = From.Get(env, self);
                loop.End = To.Get(env, self);
                loop.By = By != null ? By.Get(env, self) : loop.From <= loop.End ? 1 : -1;
                if (loop.By == 0) throw new HanabiException("'step' can't be 0.", Loc);
            }
            else loop.End = Count != null ? Math.Floor(Count.Get(env, self) + 1e-9) : double.PositiveInfinity;
        }

        public override Signal Run(Env env, Actor self)
        {
            var loop = new LoopState();
            for (var isFirst = true; Next(ref loop, isFirst, env, self, out var inner); isFirst = false)
            {
                var signal = Body.Run(inner, self);
                if (signal == Signal.Break) break;
                if (signal != Signal.None) return signal;
            }
            return Signal.None;
        }

        public override Step Advance(ScriptThread thread, ref StackEntry at, Actor self)
        {
            // Position: 0 at first, 1 after the block, 2 after `every`.
            while (true)
            {
                if (at.Position == 1)
                {
                    if (thread.Signal == Signal.Break) return Finish(thread);
                    if (thread.Signal != Signal.None) return Step.Pop;
                    at.Position = 2;
                    if (Every != null)
                    {
                        thread.WaitTime = Every.Get(at.Env, self);
                        if (thread.WaitTime > 0) return Step.Wait;
                    }
                }
                if (!Next(ref at.Loop, at.Position == 0, at.Env, self, out var inner)) return Finish(thread);
                at.Position = 1;
                if (!Body.Sync)
                {
                    thread.Push(Body, inner);
                    return Step.Continue;
                }
                thread.Signal = Body.Run(inner, self);
            }
        }
    }
}
