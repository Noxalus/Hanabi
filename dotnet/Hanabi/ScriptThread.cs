using System;

namespace Hanabi
{
    // What a statement tells the block around it.
    internal enum Signal { None, Break, Vanish }

    // What a statement that can wait tells the thread that runs it.
    internal enum Step
    {
        Continue, // it pushed a statement to run first
        Wait, // for thread.WaitTime frames
        Join, // until the threads it started are done
        Pop, // it is done, and set thread.Signal
    }

    // Where a thread is inside one statement.
    internal struct StackEntry
    {
        public Stmt Statement;
        public Env Env;
        public int Position;
        public LoopState Loop;
    }

    // A script that is waiting or running. It keeps its own stack, because Unity can't pause a C# method without garbage.
    internal sealed class ScriptThread
    {
        private const int MaxDepth = 10000;

        private StackEntry[] stack = new StackEntry[4];
        private int depth;

        public ScriptThread Parent; // waits for this one, inside `together`
        public int Pending; // how many threads this one waits for
        public double Wake, JoinWake, WaitTime;
        public Signal Signal;
        public bool Done;

        public void Reset()
        {
            Array.Clear(stack, 0, depth);
            depth = 0;
            Parent = null;
            Pending = 0;
            Signal = Signal.None;
            Done = false;
        }

        // `ref StackEntry` variables are out of date after this, so a statement has to return right away.
        public void Push(Stmt statement, Env env)
        {
            if (depth == MaxDepth) throw Errors.EndlessCalls();
            if (depth == stack.Length) Array.Resize(ref stack, depth * 2);
            stack[depth].Statement = statement;
            stack[depth].Env = env;
            depth++;
        }

        public Step Advance(Actor self)
        {
            while (depth > 0)
            {
                var step = stack[depth - 1].Statement.Advance(this, ref stack[depth - 1], self);
                if (step == Step.Pop) stack[--depth] = default;
                else if (step != Step.Continue) return step;
            }
            return Step.Pop;
        }
    }

    internal static class Errors
    {
        public static HanabiException EndlessCalls() =>
            new HanabiException("Something calls itself without end. Check for a pattern that runs itself, or a def that uses itself.");
    }
}
