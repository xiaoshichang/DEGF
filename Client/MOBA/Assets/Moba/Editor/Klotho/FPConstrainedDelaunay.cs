// Adapted from xpTURN/Klotho FPConstrainedDelaunay.cs (9f6ebdd23b26363d56667ea6989c795a4b162a1f).
// Apache-2.0, see LICENSE.txt. DEGF changes: static editor build only, native arrays,
// exact integer predicates, no snapshots, engine logger, pooled memory or time slicing.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Moba.Editor
{
    internal static class FPConstrainedDelaunay
    {
        public static int[] Triangulate(long[] xs, long[] zs, int[] constraintPairs)
        {
            if (xs == null || zs == null || xs.Length != zs.Length)
            {
                throw new ArgumentException("FPConstrainedDelaunay: xs/zs must be non-null and equal length");
            }
            if (xs.Length < 3)
            {
                throw new ArgumentException("FPConstrainedDelaunay: at least 3 vertices required");
            }

            var cdt = new Cdt(xs, zs);
            cdt.InsertAllVertices();
            cdt.InsertConstraints(constraintPairs, constraintPairs == null ? 0 : constraintPairs.Length);
            cdt.SelfCheck();
            int count = cdt.ExtractTriples(cdt.ExtractKeepMask(true), out var triples);
            Array.Sort(triples, 0, count);
            return cdt.ExtractEmit(triples, count, out _);
        }

        private static class FPGeoPredicates
        {
            public const long MAX_SNAPPED_COORD = 46340L << 10;
            public const long DOMAIN_ABS_MAX = MAX_SNAPPED_COORD * 2;

            public static int Orient2D(long ax, long ay, long bx, long by, long cx, long cy) =>
                Math.Sign((bx - ax) * (cy - ay) - (by - ay) * (cx - ax));

            public static int InCircle(long ax, long ay, long bx, long by, long cx, long cy, long dx, long dy)
            {
                ax -= dx;
                ay -= dy;
                bx -= dx;
                by -= dy;
                cx -= dx;
                cy -= dy;
                BigInteger a = ax * ax + ay * ay;
                BigInteger b = bx * bx + by * by;
                BigInteger c = cx * cx + cy * cy;
                return (a * (bx * cy - by * cx) + b * (cx * ay - cy * ax) + c * (ax * by - ay * bx)).Sign;
            }
        }

        internal sealed class Cdt
        {
            internal struct Tri
            {
                public int V0, V1, V2;      // CCW; edge k = (Vk, V(k+1)%3)
                public int N0, N1, N2;      // neighbor across edge k (-1 = none)
                // Edge marks, packed: bit k = constrained, bit k+3 = cross parity. Three bools
                // per bit would push Tri from 28 to 32 bytes; one byte lands back on 28 because
                // int*6 = 24 is already 4-aligned.
                public byte E;
                public bool Alive;
            }

            internal readonly struct EdgeMark
            {
                internal readonly bool Constrained;
                internal readonly bool CrossParity;

                internal EdgeMark(bool constrained, bool crossParity)
                {
                    Constrained = constrained;
                    CrossParity = crossParity;
                }

                internal bool Same(EdgeMark other)
                {
                    return Constrained == other.Constrained && CrossParity == other.CrossParity;
                }
            }

            internal readonly struct Triple : IComparable<Triple>
            {
                internal readonly int A, B, C;

                internal Triple(int a, int b, int c) { A = a; B = b; C = c; }

                public int CompareTo(Triple other)
                {
                    int cmp = A.CompareTo(other.A);
                    if (cmp != 0)
                    {
                        return cmp;
                    }
                    cmp = B.CompareTo(other.B);
                    return cmp != 0 ? cmp : C.CompareTo(other.C);
                }
            }

            private readonly long[] _xs;   // length = realCount + 4 ghosts
            private readonly long[] _zs;
            private readonly int _realCount;
            private readonly int[] _weld;  // input index -> canonical (first-occurrence) index
            private Tri[] _tris = new Tri[64];
            private int _triCount;

            private readonly int[] _vertexTri;  // any alive triangle containing the vertex
            private int _lastLocate;

            private readonly Stack<(int tri, int va, int vb, int apex)> _legalizeStack
                = new Stack<(int, int, int, int)>();

            internal Cdt(long[] xs, long[] zs)
            {
                _realCount = xs.Length;
                _xs = new long[_realCount + 4];
                _zs = new long[_realCount + 4];
                _weld = new int[_realCount];

                long m = FPGeoPredicates.MAX_SNAPPED_COORD;
                var seen = new Dictionary<(long, long), int>(_realCount);
                for (int i = 0; i < _realCount; i++)
                {
                    long x = xs[i], z = zs[i];
                    if (x < -m || x > m || z < -m || z > m)
                    {
                        throw new ArgumentException(
                            $"FPConstrainedDelaunay: vertex {i} outside snapped domain (|coord| <= {m})");
                    }
                    _xs[i] = x;
                    _zs[i] = z;
                    if (seen.TryGetValue((x, z), out int first))
                    {
                        _weld[i] = first;
                    }
                    else
                    {
                        seen[(x, z)] = i;
                        _weld[i] = i;
                    }
                }

                // Ghost bounding square at +-2M (fixed diagonal g0-g2).
                long g = FPGeoPredicates.DOMAIN_ABS_MAX;
                int g0 = _realCount, g1 = _realCount + 1, g2 = _realCount + 2, g3 = _realCount + 3;
                _xs[g0] = -g; _zs[g0] = -g;
                _xs[g1] = g; _zs[g1] = -g;
                _xs[g2] = g; _zs[g2] = g;
                _xs[g3] = -g; _zs[g3] = g;

                _vertexTri = new int[_realCount + 4];
                for (int i = 0; i < _realCount + 4; i++)
                {
                    _vertexTri[i] = -1;
                }

                int t0 = NewTri(g0, g1, g2);
                int t1 = NewTri(g0, g2, g3);
                SetNeighborByPair(t0, g0, g2, t1);
                SetNeighborByPair(t1, g0, g2, t0);
                _lastLocate = t0;
            }

            #region Predicate wrappers

            private int O(int a, int b, int c)
            {
                return FPGeoPredicates.Orient2D(_xs[a], _zs[a], _xs[b], _zs[b], _xs[c], _zs[c]);
            }

            private int IC(int a, int b, int c, int d)
            {
                return FPGeoPredicates.InCircle(_xs[a], _zs[a], _xs[b], _zs[b], _xs[c], _zs[c], _xs[d], _zs[d]);
            }

            private bool StrictlyBetween(int a, int b, int p)
            {
                if (p == a || p == b)
                {
                    return false;
                }
                long bx = (_xs[p] - _xs[a]) * (_xs[p] - _xs[b]);
                long bz = (_zs[p] - _zs[a]) * (_zs[p] - _zs[b]);
                return bx <= 0 && bz <= 0;
            }

            #endregion

            #region Triangle store helpers

            private int NewTri(int a, int b, int c)
            {
                System.Diagnostics.Debug.Assert(O(a, b, c) > 0,
                    "FPConstrainedDelaunay: new triangle must be CCW and non-degenerate");
                if (_triCount == _tris.Length)
                {
                    Array.Resize(ref _tris, _tris.Length * 2);
                }
                ref Tri t = ref _tris[_triCount];
                t.V0 = a; t.V1 = b; t.V2 = c;
                t.N0 = -1; t.N1 = -1; t.N2 = -1;
                t.E = 0;
                t.Alive = true;
                _vertexTri[a] = _triCount;
                _vertexTri[b] = _triCount;
                _vertexTri[c] = _triCount;
                return _triCount++;
            }

            // The edge-indexed accessors below all FOLD an out-of-range k rather than failing:
            // the `?:` reads land on slot 2, the `if/else if/else` writes land on slot 2, and the
            // bit accessors have their shift count masked to 5 bits — for k = -1 that is bit 31,
            // which against a byte is always 0. They are deliberately left that way: they sit in
            // the CDT's inner loops, and guarding all nine measured +2.9% on the Triangulate phase
            // of the Field asset (30.99 -> 31.88 ms best-of-3, with the unaffected Build phase flat
            // as a control) for a check that can only fire on an already-broken invariant.
            //
            // Instead the guard sits where the bad index is BORN. Every out-of-range k has exactly
            // one origin — EdgeIndexUndirected returning -1 for a pair that is not an edge of that
            // triangle — so refusing it there is complete for the real hazard and costs one compare
            // per pair lookup instead of one per accessor call. See RequireEdgeIndex.

            private static int Vk(in Tri t, int k) { return k == 0 ? t.V0 : k == 1 ? t.V1 : t.V2; }
            private static int Nk(in Tri t, int k) { return k == 0 ? t.N0 : k == 1 ? t.N1 : t.N2; }

            private static void SetV(ref Tri t, int k, int v)
            {
                if (k == 0)
                {
                    t.V0 = v;
                }
                else if (k == 1)
                {
                    t.V1 = v;
                }
                else
                {
                    t.V2 = v;
                }
            }

            private static void SetN(ref Tri t, int k, int n)
            {
                if (k == 0)
                {
                    t.N0 = n;
                }
                else if (k == 1)
                {
                    t.N1 = n;
                }
                else
                {
                    t.N2 = n;
                }
            }

            #region Edge marks

            // Bit layout of Tri.E: bit k = constrained (edge k), bit k+3 = cross parity (edge k).
            private const int ParityShift = 3;

            private static EdgeMark Mk(in Tri t, int k)
            {
                return new EdgeMark((t.E & (1 << k)) != 0, (t.E & (1 << (k + ParityShift))) != 0);
            }

            private static void SetMk(ref Tri t, int k, EdgeMark m)
            {
                int clear = ~((1 << k) | (1 << (k + ParityShift)));
                int set = (m.Constrained ? 1 << k : 0) | (m.CrossParity ? 1 << (k + ParityShift) : 0);
                t.E = (byte)((t.E & clear) | set);
            }

            private static void SetMarks(ref Tri t, EdgeMark m0, EdgeMark m1, EdgeMark m2)
            {
                t.E = 0;
                SetMk(ref t, 0, m0);
                SetMk(ref t, 1, m1);
                SetMk(ref t, 2, m2);
            }

            private static bool IsConstrained(in Tri t, int k)
            {
                return (t.E & (1 << k)) != 0;
            }

            private static bool CrossesParity(in Tri t, int k)
            {
                return (t.E & (1 << (k + ParityShift))) != 0;
            }

            private static void MarkConstraint(ref Tri t, int k)
            {
                t.E = (byte)((t.E | (1 << k)) ^ (1 << (k + ParityShift)));
            }

            #endregion

            private int EdgeIndexDirected(int tri, int va, int vb)
            {
                ref Tri t = ref _tris[tri];
                for (int k = 0; k < 3; k++)
                {
                    if (Vk(in t, k) == va && Vk(in t, (k + 1) % 3) == vb)
                    {
                        return k;
                    }
                }
                return -1;
            }

            private int EdgeIndexUndirected(int tri, int va, int vb)
            {
                int k = EdgeIndexDirected(tri, va, vb);
                return k >= 0 ? k : EdgeIndexDirected(tri, vb, va);
            }

            private int RequireEdgeIndex(int tri, int va, int vb, string site)
            {
                int k = EdgeIndexUndirected(tri, va, vb);
                if (k < 0)
                {
                    ThrowEdgeNotFound(tri, va, vb, site);
                }
                return k;
            }

            // Out of line: the message build must not sit in the caller's inlined body.
            [System.Runtime.CompilerServices.MethodImpl(
                System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            private static void ThrowEdgeNotFound(int tri, int va, int vb, string site)
            {
                throw new InvalidOperationException(
                    $"FPConstrainedDelaunay: {site} — ({va},{vb}) is not an edge of triangle {tri}, "
                    + "so the topology invariant is already broken. Folding the -1 onto edge 2 would "
                    + "emit a plausible but wrong navmesh that no cross-peer check can detect.");
            }

            private void SetNeighborByPair(int tri, int va, int vb, int neighbor)
            {
                int k = RequireEdgeIndex(tri, va, vb, "SetNeighborByPair");
                SetN(ref _tris[tri], k, neighbor);
            }

            private void MarkConstraintByPair(int tri, int va, int vb)
            {
                int k = RequireEdgeIndex(tri, va, vb, "MarkConstraintByPair");
                MarkConstraint(ref _tris[tri], k);
            }

            #endregion

            #region Point location (visibility walk on Delaunay)

            private enum LocateKind { Inside, OnEdge, OnVertex }

            private (int tri, LocateKind kind, int edge) Locate(int p)
            {
                int budget = 4 * _triCount + 16;
                int cur = _lastLocate;
                if (cur < 0 || !_tris[cur].Alive)
                {
                    cur = FirstAliveTri();
                }

                for (int step = 0; step < budget; step++)
                {
                    ref Tri t = ref _tris[cur];
                    int zeroEdge = -1;
                    int zeroCount = 0;
                    bool moved = false;

                    for (int k = 0; k < 3; k++)
                    {
                        int o = O(Vk(in t, k), Vk(in t, (k + 1) % 3), p);
                        if (o < 0)
                        {
                            int n = Nk(in t, k);
                            System.Diagnostics.Debug.Assert(n >= 0,
                                "Locate: walked out of the bounding square (input outside domain?)");
                            cur = n;
                            moved = true;
                            break;
                        }
                        if (o == 0)
                        {
                            zeroEdge = k;
                            zeroCount++;
                        }
                    }

                    if (moved)
                    {
                        continue;
                    }

                    _lastLocate = cur;
                    if (zeroCount == 0)
                    {
                        return (cur, LocateKind.Inside, -1);
                    }
                    if (zeroCount == 1)
                    {
                        return (cur, LocateKind.OnEdge, zeroEdge);
                    }
                    return (cur, LocateKind.OnVertex, -1);
                }

                // Deterministic fallback: linear scan (should not happen on a Delaunay walk).
                for (int i = 0; i < _triCount; i++)
                {
                    if (!_tris[i].Alive)
                    {
                        continue;
                    }
                    ref Tri t = ref _tris[i];
                    int zeroEdge = -1, zeroCount = 0;
                    bool outside = false;
                    for (int k = 0; k < 3; k++)
                    {
                        int o = O(Vk(in t, k), Vk(in t, (k + 1) % 3), p);
                        if (o < 0)
                        {
                            outside = true;
                            break;
                        }
                        if (o == 0)
                        {
                            zeroEdge = k;
                            zeroCount++;
                        }
                    }
                    if (outside)
                    {
                        continue;
                    }
                    _lastLocate = i;
                    if (zeroCount == 0)
                    {
                        return (i, LocateKind.Inside, -1);
                    }
                    if (zeroCount == 1)
                    {
                        return (i, LocateKind.OnEdge, zeroEdge);
                    }
                    return (i, LocateKind.OnVertex, -1);
                }
                throw new InvalidOperationException("FPConstrainedDelaunay: point location failed");
            }

            private int FirstAliveTri()
            {
                for (int i = 0; i < _triCount; i++)
                {
                    if (_tris[i].Alive)
                    {
                        return i;
                    }
                }
                throw new InvalidOperationException("FPConstrainedDelaunay: no alive triangles");
            }

            #endregion

            #region Vertex insertion (Lawson)

            internal void InsertAllVertices()
            {
                // Canonical vertices only, sorted by (x, z) — insertion order is input-order-free.
                var order = new List<int>(_realCount);
                for (int i = 0; i < _realCount; i++)
                {
                    if (_weld[i] == i)
                    {
                        order.Add(i);
                    }
                }
                order.Sort((a, b) =>
                {
                    int c = _xs[a].CompareTo(_xs[b]);
                    return c != 0 ? c : _zs[a].CompareTo(_zs[b]);
                });

                foreach (int p in order)
                {
                    InsertPoint(p);
                }

            }

            private void InsertPoint(int p)
            {
                var (tri, kind, edge) = Locate(p);
                System.Diagnostics.Debug.Assert(kind != LocateKind.OnVertex,
                    "InsertPoint: duplicate vertex should have been welded");

                if (kind == LocateKind.Inside)
                {
                    SplitInterior(tri, p);
                }
                else
                {
                    SplitOnEdge(tri, edge, p);
                }

                RunLegalize();
            }

            private void SplitInterior(int tIdx, int p)
            {
                int a = _tris[tIdx].V0, b = _tris[tIdx].V1, c = _tris[tIdx].V2;
                int nAB = _tris[tIdx].N0, nBC = _tris[tIdx].N1, nCA = _tris[tIdx].N2;
                EdgeMark mAB = Mk(in _tris[tIdx], 0), mBC = Mk(in _tris[tIdx], 1), mCA = Mk(in _tris[tIdx], 2);

                // Reuse tIdx as (a, b, p); allocate (b, c, p), (c, a, p).
                int t2 = NewTri(b, c, p);
                int t3 = NewTri(c, a, p);

                ref Tri t = ref _tris[tIdx];
                t.V0 = a; t.V1 = b; t.V2 = p;
                t.N0 = nAB; t.N1 = t2; t.N2 = t3;
                SetMarks(ref t, mAB, default, default);

                ref Tri u = ref _tris[t2];
                u.N0 = nBC; u.N1 = t3; u.N2 = tIdx;
                SetMk(ref u, 0, mBC);

                ref Tri w = ref _tris[t3];
                w.N0 = nCA; w.N1 = tIdx; w.N2 = t2;
                SetMk(ref w, 0, mCA);

                if (nBC >= 0)
                {
                    SetNeighborByPair(nBC, b, c, t2);
                }
                if (nCA >= 0)
                {
                    SetNeighborByPair(nCA, c, a, t3);
                }

                _vertexTri[a] = tIdx; _vertexTri[b] = tIdx; _vertexTri[c] = t2; _vertexTri[p] = tIdx;

                PushLegalize(tIdx, a, b, p);
                PushLegalize(t2, b, c, p);
                PushLegalize(t3, c, a, p);
            }

            private void SplitOnEdge(int tIdx, int edge, int p)
            {
                ref Tri told = ref _tris[tIdx];
                int a = Vk(in told, edge);
                int b = Vk(in told, (edge + 1) % 3);
                int c = Vk(in told, (edge + 2) % 3);
                int uIdx = Nk(in told, edge);
                EdgeMark mSplit = Mk(in told, edge);
                System.Diagnostics.Debug.Assert(uIdx >= 0,
                    "SplitOnEdge: point on a hull edge is impossible inside the bounding square");

                int nBC = told.N1, nCA = told.N2; // careful: recompute by pair below instead
                // Re-derive t's other neighbors/flags by explicit edge positions.
                int eBC = EdgeIndexDirected(tIdx, b, c);
                int eCA = EdgeIndexDirected(tIdx, c, a);
                nBC = Nk(in told, eBC); EdgeMark mBC = Mk(in told, eBC);
                nCA = Nk(in told, eCA); EdgeMark mCA = Mk(in told, eCA);

                ref Tri uold = ref _tris[uIdx];
                int fBA = EdgeIndexDirected(uIdx, b, a);
                System.Diagnostics.Debug.Assert(fBA >= 0, "SplitOnEdge: neighbor lost shared edge");
                int d = Vk(in uold, (fBA + 2) % 3);
                int eAD = EdgeIndexDirected(uIdx, a, d);
                int eDB = EdgeIndexDirected(uIdx, d, b);
                int nAD = Nk(in uold, eAD); EdgeMark mAD = Mk(in uold, eAD);
                int nDB = Nk(in uold, eDB); EdgeMark mDB = Mk(in uold, eDB);

                // t := (a, p, c), t2 := (p, b, c), u := (b, p, d), u2 := (p, a, d)
                int t2 = NewTri(p, b, c);
                int u2 = NewTri(p, a, d);

                ref Tri t = ref _tris[tIdx];
                t.V0 = a; t.V1 = p; t.V2 = c;
                t.N0 = u2; t.N1 = t2; t.N2 = nCA;
                SetMarks(ref t, mSplit, default, mCA);

                ref Tri tt2 = ref _tris[t2];
                tt2.N0 = uIdx; tt2.N1 = nBC; tt2.N2 = tIdx;
                SetMarks(ref tt2, mSplit, mBC, default);

                ref Tri u = ref _tris[uIdx];
                u.V0 = b; u.V1 = p; u.V2 = d;
                u.N0 = t2; u.N1 = u2; u.N2 = nDB;
                SetMarks(ref u, mSplit, default, mDB);

                ref Tri uu2 = ref _tris[u2];
                uu2.N0 = tIdx; uu2.N1 = nAD; uu2.N2 = uIdx;
                SetMarks(ref uu2, mSplit, mAD, default);

                if (nBC >= 0)
                {
                    SetNeighborByPair(nBC, b, c, t2);
                }
                if (nAD >= 0)
                {
                    SetNeighborByPair(nAD, a, d, u2);
                }

                _vertexTri[a] = tIdx; _vertexTri[b] = uIdx; _vertexTri[c] = tIdx;
                _vertexTri[d] = uIdx; _vertexTri[p] = tIdx;

                PushLegalize(tIdx, c, a, p);   // edge (c,a) opposite p
                PushLegalize(t2, b, c, p);     // edge (b,c) opposite p
                PushLegalize(uIdx, d, b, p);   // edge (d,b) opposite p
                PushLegalize(u2, a, d, p);     // edge (a,d) opposite p
            }

            private void PushLegalize(int tri, int va, int vb, int apex)
            {
                _legalizeStack.Push((tri, va, vb, apex));
            }

            private void RunLegalize()
            {
                while (_legalizeStack.Count > 0)
                {
                    var (tri, va, vb, apex) = _legalizeStack.Pop();
                    if (!_tris[tri].Alive)
                    {
                        continue;
                    }
                    int e = EdgeIndexDirected(tri, va, vb);
                    if (e < 0)
                    {
                        continue; // stale (a later flip rewrote this triangle)
                    }
                    ref Tri t = ref _tris[tri];
                    if (Vk(in t, (e + 2) % 3) != apex)
                    {
                        continue; // stale
                    }
                    if (IsConstrained(in t, e))
                    {
                        continue; // constrained edges never flip — the OR bit, not the parity:
                    }
                                  // an edge two rings share is still a wall
                    int n = Nk(in t, e);
                    if (n < 0)
                    {
                        continue;
                    }

                    int f = EdgeIndexDirected(n, vb, va);
                    System.Diagnostics.Debug.Assert(f >= 0, "Legalize: neighbor lost shared edge");
                    int d = Vk(in _tris[n], (f + 2) % 3);

                    // t = (va, vb, apex) CCW; flip iff d strictly inside its circumcircle.
                    if (IC(va, vb, apex, d) > 0)
                    {
                        Flip(tri, e, n, f);
                    }
                }
            }

            private void Flip(int tIdx, int e, int nIdx, int f)
            {
                ref Tri told = ref _tris[tIdx];
                ref Tri nold = ref _tris[nIdx];

                int a = Vk(in told, e);
                int b = Vk(in told, (e + 1) % 3);
                int p = Vk(in told, (e + 2) % 3);
                int d = Vk(in nold, (f + 2) % 3);

                int ePA = EdgeIndexDirected(tIdx, p, a);
                int eBP = EdgeIndexDirected(tIdx, b, p);
                int nPA = Nk(in told, ePA); EdgeMark mPA = Mk(in told, ePA);
                int nBP = Nk(in told, eBP); EdgeMark mBP = Mk(in told, eBP);

                int fAD = EdgeIndexDirected(nIdx, a, d);
                int fDB = EdgeIndexDirected(nIdx, d, b);
                int nADn = Nk(in nold, fAD); EdgeMark mAD = Mk(in nold, fAD);
                int nDBn = Nk(in nold, fDB); EdgeMark mDB = Mk(in nold, fDB);

                // t := (A, D, P)
                ref Tri t = ref _tris[tIdx];
                t.V0 = a; t.V1 = d; t.V2 = p;
                t.N0 = nADn; t.N1 = nIdx; t.N2 = nPA;
                SetMarks(ref t, mAD, default, mPA);

                // n := (D, B, P)
                ref Tri n = ref _tris[nIdx];
                n.V0 = d; n.V1 = b; n.V2 = p;
                n.N0 = nDBn; n.N1 = nBP; n.N2 = tIdx;
                SetMarks(ref n, mDB, mBP, default);

                if (nADn >= 0)
                {
                    SetNeighborByPair(nADn, a, d, tIdx);
                }
                if (nBP >= 0)
                {
                    SetNeighborByPair(nBP, b, p, nIdx);
                }

                _vertexTri[a] = tIdx; _vertexTri[b] = nIdx;
                _vertexTri[d] = tIdx; _vertexTri[p] = tIdx;

                PushLegalize(tIdx, a, d, p);
                PushLegalize(nIdx, d, b, p);
            }

            #endregion

            #region Constraint insertion (channel + pseudo-polygon)

            internal void InsertConstraints(int[] constraintPairs, int pairArrayCount)
            {
                if (constraintPairs == null || pairArrayCount == 0)
                {
                    return;
                }
                // pairArrayCount, not Length: the array may be an oversized pool buffer whose
                // tail is last rebake's indices.
                if (pairArrayCount < 0 || pairArrayCount > constraintPairs.Length)
                {
                    throw new ArgumentException("FPConstrainedDelaunay: pairArrayCount outside constraintPairs");
                }
                if ((pairArrayCount & 1) != 0)
                {
                    throw new ArgumentException("FPConstrainedDelaunay: constraintPairs must have even length");
                }

                for (int i = 0; i < pairArrayCount; i += 2)
                {
                    int a = constraintPairs[i];
                    int b = constraintPairs[i + 1];
                    if (a < 0 || a >= _realCount || b < 0 || b >= _realCount)
                    {
                        throw new ArgumentException($"FPConstrainedDelaunay: constraint index out of range ({a},{b})");
                    }
                    a = _weld[a];
                    b = _weld[b];
                    if (a == b)
                    {
                        continue;
                    }
                    InsertConstraint(a, b);
                }
            }

            private void InsertConstraint(int a, int b)
            {
                int guard = 0;
                while (a != b)
                {
                    if (++guard > _realCount + 8)
                    {
                        throw new InvalidOperationException("FPConstrainedDelaunay: constraint insertion made no progress (corrupt topology?)");
                    }
                    a = ConstraintStep(a, b);
                }
            }

            private int ConstraintStep(int a, int b)
            {
                // Walk the triangle fan around `a` looking for: the edge (a,b) itself, a vertex
                // exactly on the segment, or the cone triangle whose far edge the segment crosses.
                int start = _vertexTri[a];
                System.Diagnostics.Debug.Assert(start >= 0 && _tris[start].Alive, "ConstraintStep: bad vertexTri");
                int cur = start;
                int steps = 0;

                while (true)
                {
                    if (++steps > 4 * _triCount + 8)
                    {
                        throw new InvalidOperationException("FPConstrainedDelaunay: constraint fan walk did not terminate (corrupt topology?)");
                    }
                    ref Tri t = ref _tris[cur];
                    int i = t.V0 == a ? 0 : t.V1 == a ? 1 : 2;
                    System.Diagnostics.Debug.Assert(Vk(in t, i) == a, "ConstraintStep: fan lost the pivot vertex");
                    int vB = Vk(in t, (i + 1) % 3);
                    int vC = Vk(in t, (i + 2) % 3);

                    if (vB == b)
                    {
                        MarkConstrained(cur, a, b);
                        return b;
                    }

                    int oB = O(a, b, vB);
                    if (oB == 0 && StrictlyBetween(a, b, vB))
                    {
                        MarkConstrained(cur, a, vB);
                        return vB;
                    }

                    int oC = O(a, b, vC);
                    if (vC == b || (oC == 0 && StrictlyBetween(a, b, vC)))
                    {
                        // Handled when this fan triangle is visited with vC as the leading edge
                        // vertex; rotate one more step so the (a, vC) edge case is caught above.
                        int nextTri0 = Nk(in t, (i + 2) % 3);
                        System.Diagnostics.Debug.Assert(nextTri0 >= 0, "ConstraintStep: open fan around interior vertex");
                        cur = nextTri0;
                        continue;
                    }

                    // Segment enters strictly between rays a→vB (right side) and a→vC (left side)?
                    if (oB < 0 && oC > 0)
                    {
                        return CarveChannel(cur, i, a, b);
                    }

                    // Rotate CCW around a: cross edge (vC, a).
                    int nextTri = Nk(in t, (i + 2) % 3);
                    System.Diagnostics.Debug.Assert(nextTri >= 0, "ConstraintStep: open fan around interior vertex");
                    cur = nextTri;
                    System.Diagnostics.Debug.Assert(cur != start || steps < 2 || true, "fan wrap");
                    if (cur == start && steps > 1)
                    {
                        throw new InvalidOperationException(
                            "FPConstrainedDelaunay: constraint direction not found around vertex (degenerate input?)");
                    }
                }
            }

            private void MarkConstrained(int tri, int va, int vb)
            {
                MarkConstraintByPair(tri, va, vb);
                int k = RequireEdgeIndex(tri, va, vb, "MarkConstrained");
                int n = Nk(in _tris[tri], k);
                System.Diagnostics.Debug.Assert(n >= 0, "MarkConstrained: constraint on hull edge");
                if (n >= 0)
                {
                    MarkConstraintByPair(n, va, vb);
                }
            }

            private int CarveChannel(int startTri, int pivotEdge, int a, int b)
            {
                // Channel walk state: crossing edge (l = left of a→b, r = right of a→b).
                var removed = new List<int>();
                var left = new List<int>();
                var right = new List<int>();

                ref Tri t0 = ref _tris[startTri];
                int r = Vk(in t0, (pivotEdge + 1) % 3); // oB < 0 → right
                int l = Vk(in t0, (pivotEdge + 2) % 3); // oC > 0 → left
                left.Add(l);
                right.Add(r);
                removed.Add(startTri);

                int cur = startTri;
                int stop;
                int guard = 0;
                while (true)
                {
                    // Real throw (not assert-only): a corrupt walk must fail fast in Release too —
                    // the alternative is an unbounded loop on the server tick thread.
                    if (++guard > 2 * _triCount + 8)
                    {
                        throw new InvalidOperationException("FPConstrainedDelaunay: channel walk did not terminate (corrupt topology?)");
                    }

                    int e = RequireEdgeIndex(cur, l, r, "CarveChannel: crossing edge lost");
                    // The wall bit, not the parity: an edge two rings share is still a wall, and
                    // driving a third constraint through it is still a crossing, which is refused.
                    if (IsConstrained(in _tris[cur], e))
                    {
                        throw new InvalidOperationException($"Constraints {a}-{b} and {l}-{r} intersect.");
                    }

                    int next = Nk(in _tris[cur], e);
                    System.Diagnostics.Debug.Assert(next >= 0, "CarveChannel: crossed a hull edge");
                    ref Tri u = ref _tris[next];
                    int x = u.V0 != l && u.V0 != r ? u.V0 : u.V1 != l && u.V1 != r ? u.V1 : u.V2;

                    removed.Add(next);

                    if (x == b)
                    {
                        stop = b;
                        break;
                    }
                    int ox = O(a, b, x);
                    if (ox == 0 && StrictlyBetween(a, b, x))
                    {
                        stop = x;
                        break;
                    }
                    if (ox > 0)
                    {
                        l = x;   // apex joins the left polyline
                    }
                    else
                    {
                        r = x;   // apex joins the right polyline
                    }
                    if (ox > 0)
                    {
                        left.Add(x);
                    }
                    else
                    {
                        right.Add(x);
                    }
                    cur = next;
                }

                // Kill BEFORE collecting the boundary. The
                // "is this neighbour part of the channel?" test then reads the Alive flag the
                // triangles already carry, which is why the HashSet that used to answer it is
                // gone entirely — not pooled, not replaced by a stamp array, just unnecessary.
                //
                // What makes the substitution sound is that a removed triangle can never
                // neighbour a triangle an EARLIER carve killed: WireChannel re-points every
                // outside triangle at the new triangles, so nothing live still refers to a
                // corpse. That was machine-checked over the whole suite before the change
                // (stage 0), and the assert below keeps checking it.
                foreach (int tri in removed)
                {
                    _tris[tri].Alive = false;
                }

                // Record channel boundary: outer neighbor + BOTH edge-mark bits per boundary edge.
                // A channel cannot cross a constrained edge, but its boundary can run along one,
                // so a mark captured here must come back intact — carrying only the wall bit
                // would silently drop the coincidence.
                var boundary = new Dictionary<(int, int), (int tri, EdgeMark mark)>();
                foreach (int tri in removed)
                {
                    ref Tri t = ref _tris[tri];
                    for (int k = 0; k < 3; k++)
                    {
                        int n = Nk(in t, k);
                        if (n >= 0 && !_tris[n].Alive)
                        {
#if DEBUG
                            // The invariant above, stated where it is relied on: a dead
                            // neighbour must be one of THIS carve's triangles. If an earlier
                            // carve's corpse ever showed up here it would be silently treated
                            // as interior and its boundary edge would vanish from the map.
                            System.Diagnostics.Debug.Assert(removed.Contains(n),
                                "CarveChannel: dead neighbour is not part of this channel — the " +
                                "Alive-based interior test would drop a boundary edge");
#endif
                            continue;
                        }
                        int va = Vk(in t, k);
                        int vb = Vk(in t, (k + 1) % 3);
                        var key = va < vb ? (va, vb) : (vb, va);
                        boundary[key] = (n, Mk(in t, k));
                    }
                }

                // Re-triangulate both pseudo-polygons. The walk collects both polylines in a→stop
                // order; the right side's base is (stop, a), so its point list must be reversed to
                // stay in polyline order (a backwards list mis-splits the Anglada recursion once a
                // side has 2+ points — degenerate triangles / corrupt topology).
                var triples = new List<(int, int, int)>();
                TriangulatePseudo(a, stop, left, 0, left.Count, triples);
                right.Reverse();
                TriangulatePseudo(stop, a, right, 0, right.Count, triples);

                WireChannel(a, stop, triples, boundary);
                return stop;
            }

            private void TriangulatePseudo(int pa, int pb, List<int> pts, int from, int to, List<(int, int, int)> outTriples)
            {
                int count = to - from;
                if (count <= 0)
                {
                    return;
                }

                int pick = -1;
                for (int i = from; i < to; i++)
                {
                    bool ok = true;
                    for (int j = from; j < to; j++)
                    {
                        if (j == i)
                        {
                            continue;
                        }
                        if (IC(pa, pb, pts[i], pts[j]) > 0)
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok)
                    {
                        pick = i;
                        break;
                    }
                }
                System.Diagnostics.Debug.Assert(pick >= 0, "TriangulatePseudo: no Delaunay candidate (corrupt channel)");

                int c = pts[pick];
                System.Diagnostics.Debug.Assert(O(pa, pb, c) > 0, "TriangulatePseudo: candidate not left of base");
                outTriples.Add((pa, pb, c));
                TriangulatePseudo(pa, c, pts, from, pick, outTriples);
                TriangulatePseudo(c, pb, pts, pick + 1, to, outTriples);
            }

            private void WireChannel(
                int a, int stop, List<(int, int, int)> triples,
                Dictionary<(int, int), (int tri, EdgeMark mark)> boundary)
            {
                // Allocate new triangles, wire them among themselves and to the channel boundary.
                var local = new Dictionary<(int, int), (int tri, int edge)>();

                // NewTri appends and returns _triCount++, so the triangles this call creates are
                // exactly [baseTri, baseTri + triples.Count) — the list that used to record them
                // was storing a range. Read the base BEFORE the
                // loop; reading it after would silently shift the range by its own length.
                int baseTri = _triCount;
                foreach (var (ta, tb, tc) in triples)
                {
                    NewTri(ta, tb, tc);
                }
                int newTriCount = triples.Count;

                for (int idx = 0; idx < newTriCount; idx++)
                {
                    int tri = baseTri + idx;
                    ref Tri t = ref _tris[tri];
                    for (int k = 0; k < 3; k++)
                    {
                        int va = Vk(in t, k);
                        int vb = Vk(in t, (k + 1) % 3);
                        var key = va < vb ? (va, vb) : (vb, va);

                        if (local.TryGetValue(key, out var other))
                        {
                            SetN(ref _tris[tri], k, other.tri);
                            SetN(ref _tris[other.tri], other.edge, tri);
                        }
                        else
                        {
                            local[key] = (tri, k);
                        }
                    }
                }

                var baseEdge = a < stop ? (a, stop) : (stop, a);
                foreach (var kv in local)
                {
                    var key = kv.Key;
                    var (tri, edge) = kv.Value;
                    if (Nk(in _tris[tri], edge) >= 0)
                    {
                        continue; // wired internally above
                    }

                    if (key.Equals(baseEdge))
                    {
                        continue; // base edge is internal (left/right pair) — handled by local pairing
                    }

                    bool found = boundary.TryGetValue(key, out var outer);
                    System.Diagnostics.Debug.Assert(found, "WireChannel: boundary edge missing");
                    SetN(ref _tris[tri], edge, outer.tri);
                    SetMk(ref _tris[tri], edge, outer.mark);
                    if (outer.tri >= 0)
                    {
                        SetNeighborByPair(outer.tri, key.Item1, key.Item2, tri);
                    }
                }

                MarkConstrained(FindTriWithEdge(baseTri, newTriCount, a, stop), a, stop);
            }

            private int FindTriWithEdge(int baseTri, int count, int va, int vb)
            {
                for (int tri = baseTri; tri < baseTri + count; tri++)
                {
                    if (EdgeIndexUndirected(tri, va, vb) >= 0)
                    {
                        return tri;
                    }
                }
                throw new InvalidOperationException("FPConstrainedDelaunay: base edge not present after channel re-triangulation");
            }

            #endregion

            #region Extraction

            private struct IntDeque
            {
                private int[] _buf;
                private int _head;
                private int _count;

                internal IntDeque(int[] buffer)
                {
                    System.Diagnostics.Debug.Assert(
                        buffer.Length > 0 && (buffer.Length & (buffer.Length - 1)) == 0,
                        "IntDeque: capacity must be a power of two");
                    _buf = buffer;
                    _head = 0;
                    _count = 0;
                }

                internal int Count { get { return _count; } }

                internal void AddLast(int v)
                {
                    if (_count == _buf.Length)
                    {
                        Grow();
                    }
                    _buf[(_head + _count) & (_buf.Length - 1)] = v;
                    _count++;
                }

                internal void AddFirst(int v)
                {
                    if (_count == _buf.Length)
                    {
                        Grow();
                    }
                    _head = (_head - 1) & (_buf.Length - 1);
                    _buf[_head] = v;
                    _count++;
                }

                internal int RemoveFirst()
                {
                    int v = _buf[_head];
                    _head = (_head + 1) & (_buf.Length - 1);
                    _count--;
                    return v;
                }

                private void Grow()
                {
                    var next = new int[_buf.Length * 2];
                    int mask = _buf.Length - 1;
                    for (int i = 0; i < _count; i++)
                    {
                        next[i] = _buf[(_head + i) & mask];
                    }
                    _buf = next;
                    _head = 0;
                }
            }
            internal bool[] ExtractKeepMask(bool eraseOuterAndHoles)
            {
                bool[] keep = ExtractBeginKeep();
                if (eraseOuterAndHoles)
                {
                    int[] depth = ExtractBeginDepth();
                    ExtractInitDepth(depth, 0, _triCount);
                    IntDeque deque = ExtractBeginDeque();
                    ExtractSeedGhosts(depth, ref deque, 0, _triCount);
                    ExtractRelax(depth, ref deque, int.MaxValue);
                    ExtractMarkKeepParity(keep, depth, 0, _triCount);
                }
                else
                {
                    ExtractMarkKeepReal(keep, 0, _triCount);
                }
                return keep;
            }

            private bool[] ExtractBeginKeep() => new bool[_triCount];
            private int[] ExtractBeginDepth() => new int[_triCount];
            private IntDeque ExtractBeginDeque()
            {
                int capacity = 16;
                while (capacity < _triCount) capacity *= 2;
                return new IntDeque(new int[capacity]);
            }

            private void ExtractInitDepth(int[] depth, int from, int to)
            {
                for (int i = from; i < to; i++)
                {
                    depth[i] = int.MaxValue;
                }
            }

            private void ExtractSeedGhosts(int[] depth, ref IntDeque deque, int from, int to)
            {
                for (int i = from; i < to; i++)
                {
                    if (!_tris[i].Alive)
                    {
                        continue;
                    }
                    ref Tri t = ref _tris[i];
                    if (t.V0 >= _realCount || t.V1 >= _realCount || t.V2 >= _realCount)
                    {
                        depth[i] = 0;
                        deque.AddLast(i);
                    }
                }
            }

            private bool ExtractRelax(int[] depth, ref IntDeque deque, int pops)
            {
                while (pops > 0 && deque.Count > 0)
                {
                    int cur = deque.RemoveFirst();
                    ref Tri t = ref _tris[cur];
                    for (int k = 0; k < 3; k++)
                    {
                        int n = Nk(in t, k);
                        if (n < 0 || !_tris[n].Alive)
                        {
                            continue;
                        }
                        // CrossesParity, not the wall bit: an edge two rings share does not
                        // change walkability, so it must cost 0 here AND go to the front of
                        // the deque. Both uses have to move together or the 0-1 invariant
                        // (weight 1 => back) breaks and this degrades to SPFA.
                        bool crosses = CrossesParity(in t, k);
                        int nd = depth[cur] + (crosses ? 1 : 0);
                        if (nd < depth[n])
                        {
                            depth[n] = nd;
                            if (crosses)
                            {
                                deque.AddLast(n);
                            }
                            else
                            {
                                deque.AddFirst(n);
                            }
                        }
                    }
                    pops--;
                }
                return deque.Count == 0;
            }

            private void ExtractMarkKeepParity(bool[] keep, int[] depth, int from, int to)
            {
                for (int i = from; i < to; i++)
                {
                    keep[i] = _tris[i].Alive && depth[i] != int.MaxValue && (depth[i] & 1) == 1;
                }
            }

            private void ExtractMarkKeepReal(bool[] keep, int from, int to)
            {
                for (int i = from; i < to; i++)
                {
                    if (!_tris[i].Alive)
                    {
                        continue;
                    }
                    ref Tri t = ref _tris[i];
                    keep[i] = t.V0 < _realCount && t.V1 < _realCount && t.V2 < _realCount;
                }
            }
            internal int ExtractTriples(bool[] keep, out Triple[] triples)
            {
                // Canonicalize: rotate min-vertex-first (winding preserved); the caller sorts.
                triples = new Triple[_triCount];
                int kept = 0;
                ExtractRotateRange(keep, triples, 0, _triCount, ref kept);
                return kept;
            }

            private void ExtractRotateRange(bool[] keep, Triple[] triples, int from, int to, ref int kept)
            {
                for (int i = from; i < to; i++)
                {
                    if (!keep[i])
                    {
                        continue;
                    }
                    ref Tri t = ref _tris[i];
                    int a = t.V0, b = t.V1, c = t.V2;
                    while (!(a < b && a < c))
                    {
                        int tmp = a; a = b; b = c; c = tmp; // cyclic rotation keeps CCW
                    }
                    triples[kept++] = new Triple(a, b, c);
                }
            }

            internal int[] ExtractEmit(Triple[] triples, int kept, out int count)
            {
                count = kept * 3;
                int[] result = new int[count];
                ExtractEmitRange(triples, result, 0, kept);
                return result;
            }

            private void ExtractEmitRange(Triple[] triples, int[] result, int from, int to)
            {
                for (int i = from; i < to; i++)
                {
                    result[i * 3] = triples[i].A;
                    result[i * 3 + 1] = triples[i].B;
                    result[i * 3 + 2] = triples[i].C;
                }
            }

            #endregion

            #region Debug self-check

            [System.Diagnostics.Conditional("DEBUG")]
            internal void SelfCheck()
            {
                for (int i = 0; i < _triCount; i++)
                {
                    if (!_tris[i].Alive)
                    {
                        continue;
                    }
                    ref Tri t = ref _tris[i];
                    System.Diagnostics.Debug.Assert(O(t.V0, t.V1, t.V2) > 0,
                        $"SelfCheck: triangle {i} not CCW");
                    for (int k = 0; k < 3; k++)
                    {
                        int n = Nk(in t, k);
                        if (n < 0)
                        {
                            continue;
                        }
                        System.Diagnostics.Debug.Assert(_tris[n].Alive, $"SelfCheck: dead neighbor at {i}.{k}");
                        int va = Vk(in t, k);
                        int vb = Vk(in t, (k + 1) % 3);
                        int back = EdgeIndexUndirected(n, va, vb);
                        System.Diagnostics.Debug.Assert(back >= 0, $"SelfCheck: neighbor {n} lost edge of {i}");
                        System.Diagnostics.Debug.Assert(Nk(in _tris[n], back) == i,
                            $"SelfCheck: asymmetric adjacency {i}<->{n}");
                        // BOTH bits. Catches a propagation site that carried one and dropped the
                        // other — but only when the loss is one-sided; a bit dropped identically
                        // on both triangles is symmetric and passes here.
                        System.Diagnostics.Debug.Assert(Mk(in _tris[n], back).Same(Mk(in t, k)),
                            $"SelfCheck: asymmetric edge mark {i}<->{n}");
                    }
                }
            }

            #endregion
        }
    }
}
