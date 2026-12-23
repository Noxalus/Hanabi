namespace Hanabi
{
    internal static class Prelude
    {
        // The built-in shapes, written in Hanabi itself. The same text as src/prelude.js.
        public const string Source = @"
// n bullets spread evenly over the full circle
shape ring(n, out = 0) {
  let total = floor(n)
  repeat total as i { place turn: i * 360 / total, out: out }
}

// n bullets spread over an arc centred on dir
shape fan(n, across = 60, out = 0) {
  let total = floor(n)
  repeat total as i { place turn: total > 1 ? (i / (total - 1) - 0.5) * across : 0, out: out }
}

// n bullets on the same path, each one faster than the previous
shape stack(n, step = 0.4) {
  repeat n as i { place boost: i * step }
}

// n parallel bullets, side by side
shape line(n, gap = 16) {
  let total = floor(n)
  repeat total as i { place side: (i - (total - 1) / 2) * gap }
}

// an expanding polygon that keeps its straight sides
shape polygon(sides, per = 8, out = 0) {
  let corners = floor(sides)
  let each = floor(per)
  let half = 180 / corners
  repeat corners as s {
    repeat each as i {
      let a = i / each * 2 * half - half
      let reach = cos(half) / cos(a)
      place turn: s * 2 * half + a, out: out * reach, scale: reach
    }
  }
}

// n bullets in random directions, with random speed differences
shape spray(n, across = 360, vary = 0) {
  repeat n { place turn: 0 ~ across / 2, boost: 0 ~ vary }
}
";
    }
}
