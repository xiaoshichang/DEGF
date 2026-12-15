# Shared mathematics

Namespace: `DE.Share.Foundation.Mathematics`. Source: `Client/Shared/DEFramework/Scripts/DE.Share.Foundation/Mathematics`.
The same pure C# sources compile into the Unity and server foundation assemblies.

## Conventions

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

## API scope

- MathUtil: constants, clamp and relative/absolute approximate comparison.
- Vector2/3/4: arithmetic, scalar/component multiplication, length, normalization, dot product, distance, interpolation and min/max.
- Vector3 additionally provides cross product and reflection.
- Quaternion: Hamilton product, vector rotation, conjugate/inverse, axis-angle and yaw/pitch/roll construction, matrix conversion and Lerp/Slerp.
  Yaw/pitch/roll uses Y * X * Z composition (roll is applied first).
- Matrix3x3/4x4: arithmetic, matrix/vector multiplication, transpose, determinant, inverse, translation/scale/rotation construction.
  Matrix3x3 supports homogeneous 2D point transforms and linear 3D transforms; Matrix4x4 provides 3D TRS.

## Implementation and verification

- [x] Implement the foundation math types and document their conventions.
- [x] Include Unity metadata and keep the foundation assembly independent of Unity engine references.
- [x] Build both solutions, run existing tests, and perform independent mathematical code review.
- Do not add test cases, per the user's standing instruction.

Verification: framework and client builds passed with zero warnings/errors; all 22 existing tests passed.
Independent formula review completed, including the scaled-pivot and inverse-residual checks. No math-specific test cases were added.

## Fixed-point encapsulation

`FixedPoint` is currently a placeholder. **Keep its numeric representation private so the implementation can change without changing gameplay code.**
The proposed `Int64` storage and scale of 10,000 are implementation choices.

- Expose values through integer and ratio constructors, arithmetic, comparisons and explicit conversions.
  Keep raw storage, scale and bit layout out of the public API. Gameplay code must not perform its own scaling, even when carrying movement remainders across ticks.
- Define precision, rounding, overflow and division-by-zero behavior consistently across Unity and the server.
  A change in observable results requires a compatibility review for prediction and replay.
- Define units and quantization explicitly for network messages and saved data. Encode values through conversions so the format stays independent of in-memory storage.

## 2D collision queries

Start with a lightweight, in-house 2D query library using fixed-point geometry and a uniform grid for dynamic colliders.
**Gameplay depends only on the DEGF collision API.** A faster spatial index or physics engine can replace the implementation behind that API.

- Each space owns its collision world. Create it in one place. Use opaque, world-local collider IDs to register, move, enable and remove shapes.
  Keep grid cells, engine handles, native resources and numeric conversions inside the implementation.
- Expose overlap, ray and shape casts through DEGF shapes, layer masks and hit records. Use caller-owned buffers for multiple hits.
  Return collider IDs for overlaps. Cast hits include the fraction of the requested displacement and, for a new contact, its point and normal.
- Count touching as contact. Flag initial overlap at fraction zero so callers can distinguish it from a new impact. Return each collider once per query.
  For gameplay that filters targets, collect all relevant hits before selecting the first valid one.
  Resolve equal contact times by gameplay priority and stable unit ID, independently of index traversal or registration order.
- Gameplay owns entity mapping, team and skill rules, blocking, piercing and movement response. Keep engine callbacks out of battle logic.
- Before replacing the implementation, compare query cost, allocations and total tick time under the same workload, including dense groups of units.
  Preserve client and server agreement on boundary contacts, initial overlaps and first-hit selection. A faster candidate search must not omit valid hits.
