# Shared mathematics

## Floating-point types

Namespace: `DE.Share.Foundation.Mathematics`. Source: `Client/Shared/DEFramework/Scripts/DE.Share.Foundation/Mathematics`.
The same pure C# sources compile into the Unity and server foundation assemblies.

### Conventions

- Components use float; normalization and inversion use double intermediates.
- Types are immutable value types. Equality and hash codes use exact component values; use Approximately for tolerance-based comparisons.
- Division and homogeneous-coordinate guards reject exact positive/negative zero; small nonzero values remain valid.
- Angles are radians. Rotations use the right-hand rule. Quaternion components are X, Y, Z, W.
- Matrices expose row-major M11... entries and a zero-based [row, column] indexer. They multiply column vectors.
- A * B applies B first for matrices and quaternions. TRS is Translation * Rotation * Scale.
- Matrix4x4.TransformPoint uses homogeneous W division; TransformVector ignores translation.
- Operations assume finite inputs and do not validate NaN, infinity or overflow results.
- Vector and quaternion Normalize reject zero inputs. TryNormalize returns false and the zero vector or identity quaternion.
- Rotation operations normalize their quaternion input.
- Inverse rejects singular input; TryInverse returns false with Zero for matrices and Identity for quaternions.
  Matrices also reject numerically rank-deficient input through scaled pivot checks and check both inverse-product residuals after float conversion.
- Lerp and Slerp clamp the interpolation parameter to [0, 1]. Quaternion interpolation follows the shortest rotation path.

### API scope

- MathUtil: constants, clamp and relative/absolute approximate comparison.
- Vector2/3/4: arithmetic, scalar/component multiplication, length, normalization, dot product, distance, interpolation and min/max.
- Vector3 additionally provides cross product and reflection.
- Quaternion: Hamilton product, vector rotation, conjugate/inverse, axis-angle and yaw/pitch/roll construction, matrix conversion and Lerp/Slerp.
  Yaw/pitch/roll uses Y * X * Z composition (roll is applied first).
- Matrix3x3/4x4: arithmetic, matrix/vector multiplication, transpose, determinant, inverse, translation/scale/rotation construction.
  Matrix3x3 supports homogeneous 2D point transforms and linear 3D transforms; Matrix4x4 provides 3D TRS.

### Implementation and verification

- [x] Implement the foundation math types and document their conventions.
- [x] Include Unity metadata and keep the foundation assembly independent of Unity engine references.
- [x] Build both solutions, run existing tests, and perform independent mathematical code review.
- Do not add test cases, per the user's standing instruction.

Verification: framework and client builds passed with zero warnings/errors; all 22 existing tests passed.
Independent formula review completed, including the scaled-pivot and inverse-residual checks. No math-specific test cases were added.

## Fixed-point encapsulation

[FixedNumerics](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedNumerics) is part of `Moba.Shared.Battle` and uses only the standard library.
Unity and the server [compile the same C# 9 sources](../Infrastructure.md#moba-战斗逻辑库).
The old internal placeholder under `DE.Share.Foundation` is unrelated. Consumers use the `FixedNumerics` namespace.

**Keep the numeric representation private so the implementation can change without changing gameplay code.**
The current implementation stores signed 64-bit values at a resolution of 0.0001 and widens intermediate products when needed.

- [FixedPoint](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedNumerics/FixedPoint.cs) provides `FromInt` and `FromRatio`.
  Ratios, multiplication, division and integer conversions truncate toward zero.
  Zero divisors throw `DivideByZeroException`. Out-of-range results throw `OverflowException`.
- [FixedMath](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedNumerics/FixedMath.cs) rounds ties away from zero in `Round`.
  `Sqrt` rounds down and rejects negative inputs. `Lerp` clamps the amount to [0, 1].
- [FixedVector2](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedNumerics/FixedVector2.cs)
  retains unscaled products internally for length and normalization.
  For a zero vector, `TryNormalize` returns false and zero, and `Normalize` throws.
  `WithinDistance` compares the exact squared distance with the squared sum of two nonnegative lengths.
- [WideFixed](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedNumerics/WideFixed.cs) preserves exact sums, differences, products and comparisons.
  Widen an operand **before** multiplying or subtracting. `Divide` and `EvaluateRoot(a, b, r, d)` return a `FixedPoint` with a single final truncation.
  The latter evaluates `(a + b * sqrt(r)) / d` for nonnegative `r` and nonzero `d`. Storage and scaling remain internal to the math library.

Use explicit float and double casts at system boundaries. They convert through decimal. Prefer integer ratios inside simulation code.
Very small nonzero vectors may have a quantized `LengthSquared` of zero. Compare the vector itself to `Zero` when checking for zero.
`MoveTowards` returns a reachable target exactly. Otherwise it truncates each displacement component toward zero.
Very small diagonal steps may produce no movement.

- Expose values through integer and ratio constructors, arithmetic, comparisons and explicit conversions.
  Keep raw storage, scale and bit layout out of the public API. Gameplay code must not perform its own scaling, even when carrying movement remainders across ticks.
- Define precision, rounding, overflow and division-by-zero behavior consistently across Unity and the server.
  A change in observable results requires a compatibility review for prediction and replay.
- Define units and quantization explicitly for network messages and saved data. Encode values through conversions so the format stays independent of in-memory storage.

## 2D geometry

[Geometry2D](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Collision2D/Geometry/Geometry2D.cs)
and its [immutable shapes](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Collision2D/Geometry/Shapes.cs)
live in the `Collision2D` namespace in `Moba.Shared.Battle`. Geometry code uses only the public API of `FixedNumerics`.
Both modules remain independent of DEGF and Unity.
Radii must be nonnegative. Each box minimum must be at most the corresponding maximum. A zero-length segment is a point.

| Query | Inputs and result |
| --- | --- |
| `Contains` | Shape and point. All shapes include their boundaries. |
| `ClosestPoint` | Shape and point. A point inside the shape projects to itself. |
| `Distance`, `DistanceSquared` | Shape and point. Both give zero inside the shape. The squared result is computed before quantizing the distance. |
| `Intersects` | Same-shape pairs, segment–circle, segment–box, circle–box, capsule–segment, capsule–circle and capsule–box. Tangency counts. |
| `Raycast` | A finite segment against a circle, box, segment or capsule. Both ends of the cast are included. |
| `CircleCast` | A circle and its displacement against any of the four shapes. A second displacement is accepted for a moving target circle. |

Use `Contains` or `Intersects` for decisions. A nonzero distance can round down to zero. Points and normals are quantized component by component.

```csharp
using Collision2D;
using FixedNumerics;

var projectile = new Circle2D(new FixedVector2(0, 0), FixedPoint.FromRatio(1, 10));
var target = new Circle2D(new FixedVector2(3, 0), FixedPoint.FromRatio(1, 2));
var projectileDelta = new FixedVector2(4, 0);
var targetDelta = new FixedVector2(-1, 0);
bool contact = Geometry2D.CircleCast(projectile, projectileDelta, target, targetDelta, out var hit);
```

[Casts](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Collision2D/Geometry/Geometry2D.Cast.cs) use linear motion over one common interval.
Pass displacements in world units.
Split a path at changes in direction. A miss returns `false` and a default hit record.

- Touching or overlapping at the start returns `InitialOverlap = true`, fraction zero, the initial moving center and a zero normal.
  A stationary query can only hit at the start.
- For a new impact, `Point` is the world contact point. `Normal` points from the target toward the moving shape.
  A ray hitting a segment uses the facing normal. A point hitting a point uses the direction opposite relative motion.
- Within a single cast, [contact times](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Collision2D/Geometry/Geometry2D.ContactTime.cs)
  are compared before quantization.
  The returned `Fraction` is truncated to the fixed-point resolution in [0, 1]. Check `InitialOverlap` to distinguish very early hits from initial contact.
  A point reconstructed from the rounded fraction may differ from the returned contact point.

## 2D collision queries

M2-01 will add collider registration, indexing and filtering to `Collision2D`. DEGF will manage each world's lifetime.
M1-04 only operates on the shapes supplied by the caller.

Start with a lightweight, in-house 2D query library using fixed-point geometry and a uniform grid for dynamic colliders.
**Gameplay depends only on the public collision API.** A faster spatial index or physics engine can replace the implementation behind that API.

- Each space owns its collision world. Create it in one place. Use opaque, world-local collider IDs to register, move, enable and remove shapes.
  Keep grid cells, engine handles, native resources and numeric conversions inside the implementation.
- Expose overlap, ray and shape casts through `Collision2D` shapes, layer masks and hit records. Use caller-owned buffers for multiple hits.
  Return collider IDs for overlaps. Cast hits include the fraction of the requested displacement and, for a new contact, its point and normal.
- Count touching as contact. Flag initial overlap at fraction zero so callers can distinguish it from a new impact. Return each collider once per query.
  For gameplay that filters targets, collect all relevant hits before selecting the first valid one.
  Resolve equal contact times by gameplay priority and stable unit ID, independently of index traversal or registration order.
- Gameplay owns entity mapping, team and skill rules, blocking, piercing and movement response. Keep engine callbacks out of battle logic.
- Before replacing the implementation, compare query cost, allocations and total tick time under the same workload, including dense groups of units.
  Preserve client and server agreement on boundary contacts, initial overlaps and first-hit selection. A faster candidate search must not omit valid hits.
