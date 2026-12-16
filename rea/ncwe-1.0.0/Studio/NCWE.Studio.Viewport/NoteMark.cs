using System.Numerics;
using NCWE.Core;

namespace NCWE.Studio.Viewport;

internal sealed record NoteMark(int Number, NoteKind Kind, Vector3[] Points, string Text, bool Draft, bool Selected = false);
