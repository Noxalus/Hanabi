// Angle helpers shared by the compiler and the runtime.

// Angles are in degrees: 0 points up and they grow clockwise.
const RAD = Math.PI / 180;
export const sin = (deg) => Math.sin(deg * RAD);
export const cos = (deg) => Math.cos(deg * RAD);
export const angleOf = (dx, dy) => Math.atan2(dx, -dy) / RAD;
export const mod = (a, b) => a - b * Math.floor(a / b);
// Signed difference between two angles, by the shortest way round.
export const shortestTurn = (from, to) => mod(to - from + 180, 360) - 180;
