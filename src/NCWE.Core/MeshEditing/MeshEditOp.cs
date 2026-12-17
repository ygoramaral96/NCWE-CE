// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Serialization;

namespace NCWE.Core.MeshEditing;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "op")]
[JsonDerivedType(typeof(CutBoxOp), "cut")]
[JsonDerivedType(typeof(TransformVerticesOp), "transform")]
[JsonDerivedType(typeof(DeleteFacesOp), "delete")]
[JsonDerivedType(typeof(ExtrudeFacesOp), "extrude")]
[JsonDerivedType(typeof(SubdivideFacesOp), "subdivide")]
[JsonDerivedType(typeof(FlipFacesOp), "flip")]
[JsonDerivedType(typeof(NormalsOp), "normals")]
[JsonDerivedType(typeof(UvProjectOp), "uv-project")]
[JsonDerivedType(typeof(UvTransformOp), "uv-transform")]
[JsonDerivedType(typeof(UvMoveOp), "uv-move")]
[JsonDerivedType(typeof(UvCornersOp), "uv-corners")]
[JsonDerivedType(typeof(UvSeamsOp), "uv-seams")]
[JsonDerivedType(typeof(UvPinsOp), "uv-pins")]
[JsonDerivedType(typeof(MoveFacesToPartOp), "set-part")]
[JsonDerivedType(typeof(AddTrianglesOp), "add-triangles")]
[JsonDerivedType(typeof(TwoSidedOp), "two-sided")]
public abstract record MeshEditOp
{
	public abstract string Describe();
}
