// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Core.Terrain;

public sealed class TerrainSculptor(ITerrainSource source)
{
	private readonly ConcurrentDictionary<TerrainCell, TerrainBase?> _bases = new ConcurrentDictionary<TerrainCell, TerrainBase>();

	private readonly ConcurrentDictionary<TerrainCell, Task> _loading = new ConcurrentDictionary<TerrainCell, Task>();

	private readonly Dictionary<TerrainCell, (string Hash, TerrainCellEdit Edit)> _committed = new Dictionary<TerrainCell, (string, TerrainCellEdit)>();

	private readonly Dictionary<TerrainCell, TerrainCellEdit> _working = new Dictionary<TerrainCell, TerrainCellEdit>();

	private readonly Dictionary<TerrainCell, int> _generations = new Dictionary<TerrainCell, int>();

	private TerrainBrush? _brush;

	private float? _flattenTarget;

	private readonly Dictionary<string, TerrainShape> _shapes = new Dictionary<string, TerrainShape>(StringComparer.Ordinal);

	private readonly Dictionary<TerrainCell, List<ShapeField>> _shapeFields = new Dictionary<TerrainCell, List<ShapeField>>();

	private readonly Dictionary<TerrainCell, (int Generation, TerrainCellEdit? Edit)> _effective = new Dictionary<TerrainCell, (int, TerrainCellEdit)>();

	private const int CellSteps = 256;

	private Vector2 _rampStart;

	private float? _rampStartHeight;

	private readonly HashSet<TerrainCell> _rampCells = new HashSet<TerrainCell>();

	private int _erosionSeed;

	public int Version { get; private set; }

	public bool Stroking => (object)_brush != null;

	public TerrainBrush? Brush => _brush;

	public IEnumerable<TerrainCell> LoadedCells => from b in _bases
		where b.Value != null
		select b.Key;

	public bool Pending => !_loading.IsEmpty;

	public IEnumerable<TerrainCell> EditedCells => _committed.Keys.Union(_working.Keys).Union(_shapeFields.Keys.Where((TerrainCell c) => Effective(c) != null));

	public IReadOnlyCollection<TerrainShape> Shapes => _shapes.Values;

	public IEnumerable<TerrainCell> ShapedCells => _shapeFields.Keys;

	public IEnumerable<TerrainCell> StrokeCells => _working.Keys;

	public Vector2? RampStart
	{
		get
		{
			TerrainBrush? brush = _brush;
			if ((object)brush == null || brush.Kind != TerrainBrushKind.Ramp)
			{
				return null;
			}
			return _rampStart;
		}
	}

	public event Action<TerrainCell>? BaseLoaded;

	public TerrainBase? Base(TerrainCell cell)
	{
		if (!_bases.TryGetValue(cell, out TerrainBase value))
		{
			return null;
		}
		return value;
	}

	public bool IsKnown(TerrainCell cell)
	{
		return _bases.ContainsKey(cell);
	}

	public void Ensure(IEnumerable<TerrainCell> cells)
	{
		foreach (TerrainCell cell in cells)
		{
			if (_bases.ContainsKey(cell) || _loading.ContainsKey(cell))
			{
				continue;
			}
			_loading[cell] = Task.Run(() =>
			{
				TerrainBase terrainBase = null;
				try
				{
					terrainBase = source.Read(cell);
				}
				catch (Exception)
				{
					terrainBase = null;
				}
				_bases[cell] = terrainBase;
				_loading.TryRemove(cell, out Task _);
				if (terrainBase != null)
				{
					BaseLoaded?.Invoke(cell);
				}
			});
		}
	}

	public void Load(IEnumerable<TerrainCell> cells, CancellationToken cancellation = default(CancellationToken))
	{
		foreach (TerrainCell cell in cells)
		{
			if (_loading.TryGetValue(cell, out Task value))
			{
				value.Wait(cancellation);
			}
			if (!_bases.ContainsKey(cell))
			{
				_bases[cell] = source.Read(cell, cancellation);
			}
		}
	}

	public int Generation(TerrainCell cell)
	{
		return _generations.GetValueOrDefault(cell);
	}

	public TerrainCellEdit? Edit(TerrainCell cell)
	{
		if (!_working.TryGetValue(cell, out TerrainCellEdit value))
		{
			if (!_committed.TryGetValue(cell, out (string, TerrainCellEdit) value2))
			{
				return null;
			}
			return value2.Item2;
		}
		return value;
	}

	public void SetShapes(IEnumerable<TerrainShape> shapes)
	{
		Dictionary<string, TerrainShape> dictionary = new Dictionary<string, TerrainShape>(StringComparer.Ordinal);
		foreach (TerrainShape shape2 in shapes)
		{
			dictionary[shape2.Key] = shape2;
		}
		KeyValuePair<string, TerrainShape>[] array = _shapes.ToArray();
		string key;
		TerrainShape value;
		foreach (KeyValuePair<string, TerrainShape> keyValuePair in array)
		{
			keyValuePair.Deconstruct(out key, out value);
			string key2 = key;
			TerrainShape terrainShape = value;
			if (!dictionary.TryGetValue(key2, out var value2) || value2 != terrainShape)
			{
				RemoveShape(key2);
			}
		}
		foreach (KeyValuePair<string, TerrainShape> item in dictionary)
		{
			item.Deconstruct(out key, out value);
			string key3 = key;
			TerrainShape shape = value;
			if (!_shapes.ContainsKey(key3))
			{
				AddShape(shape);
			}
		}
	}

	private void RemoveShape(string key)
	{
		_shapes.Remove(key);
		KeyValuePair<TerrainCell, List<ShapeField>>[] array = _shapeFields.ToArray();
		for (int i = 0; i < array.Length; i++)
		{
			var (terrainCell2, list2) = array[i];
			if (list2.RemoveAll((ShapeField f) => f.Shape.Key == key) != 0)
			{
				if (list2.Count == 0)
				{
					_shapeFields.Remove(terrainCell2);
				}
				Touch(terrainCell2);
			}
		}
	}

	private void AddShape(TerrainShape shape)
	{
		_shapes[shape.Key] = shape;
		if (shape.Line.Length < 2)
		{
			return;
		}
		float num = 0f;
		Vector3[] line = shape.Line;
		for (int i = 0; i < line.Length; i++)
		{
			Vector3 vector = line[i];
			float x = num;
			float? num2 = UserHeightAt(new Vector2(vector.X, vector.Y));
			float y;
			if (num2.HasValue)
			{
				float valueOrDefault = num2.GetValueOrDefault();
				y = MathF.Abs(vector.Z - 0.2f - valueOrDefault);
			}
			else
			{
				y = 10f;
			}
			num = MathF.Max(x, y);
		}
		float num3 = TerrainShaping.Reach(shape, num);
		Vector2 position = new Vector2(shape.Line.Min((Vector3 p) => p.X), shape.Line.Min((Vector3 p) => p.Y)) - new Vector2(num3);
		Vector2 position2 = new Vector2(shape.Line.Max((Vector3 p) => p.X), shape.Line.Max((Vector3 p) => p.Y)) + new Vector2(num3);
		TerrainCell terrainCell = TerrainCell.At(position);
		TerrainCell terrainCell2 = TerrainCell.At(position2);
		for (int num4 = terrainCell.Y; num4 <= terrainCell2.Y; num4++)
		{
			for (int num5 = terrainCell.X; num5 <= terrainCell2.X; num5++)
			{
				TerrainCell terrainCell3 = new TerrainCell(num5, num4);
				ShapeField shapeField = TerrainShaping.Rasterize(shape, terrainCell3, num3);
				if ((object)shapeField != null)
				{
					if (!_shapeFields.TryGetValue(terrainCell3, out List<ShapeField> value))
					{
						value = (_shapeFields[terrainCell3] = new List<ShapeField>());
					}
					value.Add(shapeField);
					value.Sort((ShapeField a, ShapeField b) => string.CompareOrdinal(a.Shape.Key, b.Shape.Key));
					Touch(terrainCell3);
				}
			}
		}
	}

	public TerrainCellEdit? Effective(TerrainCell cell)
	{
		TerrainCellEdit terrainCellEdit = Edit(cell);
		if (!_shapeFields.TryGetValue(cell, out List<ShapeField> value))
		{
			return terrainCellEdit;
		}
		int num = Generation(cell);
		if (_effective.TryGetValue(cell, out (int, TerrainCellEdit) value2) && value2.Item1 == num)
		{
			return value2.Item2;
		}
		TerrainBase terrainBase = Base(cell);
		if (terrainBase == null)
		{
			return terrainCellEdit;
		}
		float[] array = null;
		for (int i = 0; i < 257; i++)
		{
			for (int j = 0; j < 257; j++)
			{
				int num2 = TerrainBase.Index(j, i);
				float num3 = terrainBase.VisualAt(j, i);
				if (float.IsNaN(num3))
				{
					continue;
				}
				float? num4;
				if (terrainCellEdit == null)
				{
					num4 = null;
				}
				else
				{
					float[]? height = terrainCellEdit.Height;
					num4 = ((height != null) ? new float?(height[num2]) : ((float?)null));
				}
				float? num5 = num4;
				float valueOrDefault = num5.GetValueOrDefault();
				float num6 = TerrainShaping.Apply(value, num2, num3 + valueOrDefault) - num3;
				if (!(MathF.Abs(num6 - valueOrDefault) < 0.0001f))
				{
					if (array == null)
					{
						float[] array2 = terrainCellEdit?.Height;
						array = ((array2 != null) ? ((float[])array2.Clone()) : new float[66049]);
					}
					array[num2] = num6;
				}
			}
		}
		bool[] array3 = null;
		for (int k = 0; k < 128; k++)
		{
			for (int l = 0; l < 128; l++)
			{
				int num7 = k * 128 + l;
				if (terrainCellEdit != null)
				{
					bool[]? noPlants = terrainCellEdit.NoPlants;
					if (((noPlants != null) ? new bool?(noPlants[num7]) : ((bool?)null)) == true)
					{
						continue;
					}
				}
				if (TerrainShaping.ClearsPlants(value, TerrainBase.Index(2 * l + 1, 2 * k + 1)))
				{
					if (array3 == null)
					{
						bool[] array4 = terrainCellEdit?.NoPlants;
						array3 = ((array4 != null) ? ((bool[])array4.Clone()) : new bool[16384]);
					}
					array3[num7] = true;
				}
			}
		}
		TerrainCellEdit terrainCellEdit2 = ((array == null && array3 == null) ? terrainCellEdit : new TerrainCellEdit
		{
			Cell = cell,
			Height = (array ?? terrainCellEdit?.Height),
			Holes = terrainCellEdit?.Holes,
			Paint = terrainCellEdit?.Paint,
			NoPlants = (array3 ?? terrainCellEdit?.NoPlants)
		});
		_effective[cell] = (num, terrainCellEdit2);
		return terrainCellEdit2;
	}

	public void SetCommitted(IReadOnlyDictionary<string, TerrainCellData> terrain)
	{
		HashSet<TerrainCell> seen = new HashSet<TerrainCell>();
		foreach (var (text2, terrainCellData2) in terrain)
		{
			TerrainCell terrainCell;
			try
			{
				terrainCell = TerrainCell.Parse(text2);
			}
			catch (FormatException)
			{
				continue;
			}
			seen.Add(terrainCell);
			if (!_committed.TryGetValue(terrainCell, out (string, TerrainCellEdit) value) || !(value.Item1 == terrainCellData2.Hash))
			{
				TerrainCellEdit item;
				try
				{
					item = terrainCellData2.Read();
				}
				catch (InvalidDataException)
				{
					continue;
				}
				_committed[terrainCell] = (terrainCellData2.Hash, item);
				Touch(terrainCell);
			}
		}
		TerrainCell[] array = _committed.Keys.Where((TerrainCell c) => !seen.Contains(c)).ToArray();
		foreach (TerrainCell terrainCell2 in array)
		{
			_committed.Remove(terrainCell2);
			Touch(terrainCell2);
		}
	}

	private void Touch(TerrainCell cell)
	{
		_generations[cell] = _generations.GetValueOrDefault(cell) + 1;
		Version++;
	}

	private static (TerrainCell Cell, int X, int Y) Owner(long gx, long gy)
	{
		int num = (int)Math.Floor((double)gx / 256.0);
		int num2 = (int)Math.Floor((double)gy / 256.0);
		return (Cell: new TerrainCell(num + 16384, num2 + 16384), X: (int)(gx - (long)num * 256L), Y: (int)(gy - (long)num2 * 256L));
	}

	private static IEnumerable<(TerrainCell Cell, int X, int Y)> Holders(long gx, long gy)
	{
		var (cell, x, y) = Owner(gx, gy);
		yield return (Cell: cell, X: x, Y: y);
		if (x == 0)
		{
			yield return (Cell: cell with
			{
				X = cell.X - 1
			}, X: 256, Y: y);
		}
		if (y == 0)
		{
			yield return (Cell: cell with
			{
				Y = cell.Y - 1
			}, X: x, Y: 256);
		}
		if (x == 0 && y == 0)
		{
			yield return (Cell: new TerrainCell(cell.X - 1, cell.Y - 1), X: 256, Y: 256);
		}
	}

	public float? LatticeDelta(long gx, long gy)
	{
		return LatticeDelta(gx, gy, committed: false);
	}

	private float? LatticeDelta(long gx, long gy, bool committed)
	{
		foreach (var item4 in Holders(gx, gy))
		{
			TerrainCell item = item4.Cell;
			int item2 = item4.X;
			int item3 = item4.Y;
			TerrainBase terrainBase = Base(item);
			if (terrainBase == null)
			{
				continue;
			}
			object obj;
			if (committed)
			{
				obj = (_committed.TryGetValue(item, out (string, TerrainCellEdit) value) ? value.Item2 : null);
			}
			else
			{
				obj = Edit(item);
			}
			int num = TerrainBase.Index(item2, item3);
			float[] array = ((TerrainCellEdit)obj)?.Height;
			float num2 = ((array != null) ? array[num] : 0f);
			if (_shapeFields.TryGetValue(item, out List<ShapeField> value2))
			{
				float num3 = terrainBase.VisualAt(item2, item3);
				if (!float.IsNaN(num3))
				{
					num2 = TerrainShaping.Apply(value2, num, num3 + num2) - num3;
				}
			}
			return num2;
		}
		return null;
	}

	private float? UserLatticeDelta(long gx, long gy)
	{
		foreach (var (cell, x, y) in Holders(gx, gy))
		{
			if (Base(cell) != null)
			{
				float[] array = Edit(cell)?.Height;
				return (array != null) ? array[TerrainBase.Index(x, y)] : 0f;
			}
		}
		return null;
	}

	public float CommittedDeltaAt(Vector2 position)
	{
		return DeltaAt(position, committed: true);
	}

	public float? LatticeHeight(long gx, long gy)
	{
		foreach (var item4 in Holders(gx, gy))
		{
			TerrainCell item = item4.Cell;
			int item2 = item4.X;
			int item3 = item4.Y;
			TerrainBase terrainBase = Base(item);
			if (terrainBase != null)
			{
				float num = terrainBase.VisualAt(item2, item3);
				if (!float.IsNaN(num))
				{
					int num2 = TerrainBase.Index(item2, item3);
					float[] array = Edit(item)?.Height;
					float num3 = num + ((array != null) ? array[num2] : 0f);
					List<ShapeField> value;
					return _shapeFields.TryGetValue(item, out value) ? TerrainShaping.Apply(value, num2, num3) : num3;
				}
			}
		}
		return null;
	}

	private float? UserLatticeHeight(long gx, long gy)
	{
		foreach (var item4 in Holders(gx, gy))
		{
			TerrainCell item = item4.Cell;
			int item2 = item4.X;
			int item3 = item4.Y;
			TerrainBase terrainBase = Base(item);
			if (terrainBase != null)
			{
				float num = terrainBase.VisualAt(item2, item3);
				if (!float.IsNaN(num))
				{
					float[] array = Edit(item)?.Height;
					return num + ((array != null) ? array[TerrainBase.Index(item2, item3)] : 0f);
				}
			}
		}
		return null;
	}

	public float? EditedGroundAt(Vector2 position)
	{
		return UserHeightAt(position);
	}

	private float? UserHeightAt(Vector2 position)
	{
		float num = position.X / 0.5f;
		float num2 = position.Y / 0.5f;
		long num3 = (long)MathF.Floor(num);
		long num4 = (long)MathF.Floor(num2);
		float amount = num - (float)num3;
		float amount2 = num2 - (float)num4;
		float? num5 = UserLatticeHeight(num3, num4);
		if (num5.HasValue)
		{
			float valueOrDefault = num5.GetValueOrDefault();
			num5 = UserLatticeHeight(num3 + 1, num4);
			if (num5.HasValue)
			{
				float valueOrDefault2 = num5.GetValueOrDefault();
				num5 = UserLatticeHeight(num3, num4 + 1);
				if (num5.HasValue)
				{
					float valueOrDefault3 = num5.GetValueOrDefault();
					num5 = UserLatticeHeight(num3 + 1, num4 + 1);
					if (num5.HasValue)
					{
						float valueOrDefault4 = num5.GetValueOrDefault();
						return float.Lerp(float.Lerp(valueOrDefault, valueOrDefault2, amount), float.Lerp(valueOrDefault3, valueOrDefault4, amount), amount2);
					}
				}
			}
		}
		return null;
	}

	public float DeltaAt(Vector2 position)
	{
		return DeltaAt(position, committed: false);
	}

	private float DeltaAt(Vector2 position, bool committed)
	{
		float num = position.X / 0.5f;
		float num2 = position.Y / 0.5f;
		long num3 = (long)MathF.Floor(num);
		long num4 = (long)MathF.Floor(num2);
		float amount = num - (float)num3;
		float amount2 = num2 - (float)num4;
		return float.Lerp(float.Lerp(D(num3, num4), D(num3 + 1, num4), amount), float.Lerp(D(num3, num4 + 1), D(num3 + 1, num4 + 1), amount), amount2);
		float D(long x, long y)
		{
			return LatticeDelta(x, y, committed).GetValueOrDefault();
		}
	}

	public float? HeightAt(Vector2 position)
	{
		float num = position.X / 0.5f;
		float num2 = position.Y / 0.5f;
		long num3 = (long)MathF.Floor(num);
		long num4 = (long)MathF.Floor(num2);
		float amount = num - (float)num3;
		float amount2 = num2 - (float)num4;
		float? num5 = LatticeHeight(num3, num4);
		if (num5.HasValue)
		{
			float valueOrDefault = num5.GetValueOrDefault();
			num5 = LatticeHeight(num3 + 1, num4);
			if (num5.HasValue)
			{
				float valueOrDefault2 = num5.GetValueOrDefault();
				num5 = LatticeHeight(num3, num4 + 1);
				if (num5.HasValue)
				{
					float valueOrDefault3 = num5.GetValueOrDefault();
					num5 = LatticeHeight(num3 + 1, num4 + 1);
					if (num5.HasValue)
					{
						float valueOrDefault4 = num5.GetValueOrDefault();
						return float.Lerp(float.Lerp(valueOrDefault, valueOrDefault2, amount), float.Lerp(valueOrDefault3, valueOrDefault4, amount), amount2);
					}
				}
			}
		}
		return null;
	}

	public bool IsHole(Vector2 position)
	{
		TerrainCell cell = TerrainCell.At(position);
		bool[] array = Edit(cell)?.Holes;
		if (array == null)
		{
			return false;
		}
		Vector2 vector = position - cell.Minimum;
		int num = Math.Clamp((int)vector.X, 0, 127);
		int num2 = Math.Clamp((int)vector.Y, 0, 127);
		return array[num2 * 128 + num];
	}

	public Vector3? Raycast(Vector3 origin, Vector3 direction, float maxDistance = 2000f)
	{
		if (direction.LengthSquared() < 1E-12f)
		{
			return null;
		}
		direction = Vector3.Normalize(direction);
		float num = 0.5f;
		float num2 = 0f;
		bool? flag = null;
		for (float num3 = 0f; num3 <= maxDistance; num3 += num)
		{
			Vector3 vector = origin + direction * num3;
			float? num4 = HeightAt(new Vector2(vector.X, vector.Y));
			if (num4.HasValue)
			{
				float valueOrDefault = num4.GetValueOrDefault();
				num = 0.5f;
				bool flag2 = vector.Z >= valueOrDefault;
				if (flag == true && !flag2)
				{
					float num5 = num2;
					float num6 = num3;
					for (int i = 0; i < 20; i++)
					{
						float num7 = (num5 + num6) / 2f;
						Vector3 vector2 = origin + direction * num7;
						num4 = HeightAt(new Vector2(vector2.X, vector2.Y));
						if (num4.HasValue)
						{
							float valueOrDefault2 = num4.GetValueOrDefault();
							if (vector2.Z >= valueOrDefault2)
							{
								num5 = num7;
								continue;
							}
						}
						num6 = num7;
					}
					Vector3 vector3 = origin + direction * num6;
					if (!IsHole(new Vector2(vector3.X, vector3.Y)))
					{
						Vector3 value = vector3;
						value.Z = HeightAt(new Vector2(vector3.X, vector3.Y)) ?? vector3.Z;
						return value;
					}
				}
				flag = flag2;
				num2 = num3;
			}
			else
			{
				flag = null;
				num2 = num3;
				num = Math.Min(num * 1.5f, 4f);
			}
		}
		return null;
	}

	public void BeginStroke(TerrainBrush brush, Vector2 start)
	{
		CancelStroke();
		_brush = brush.Validated();
		_flattenTarget = _brush.TargetHeight ?? HeightAt(start);
		_rampStart = start;
		_rampStartHeight = HeightAt(start);
		_rampCells.Clear();
		_erosionSeed = _brush.Seed * 7919;
	}

	public void CancelStroke()
	{
		if ((object)_brush != null)
		{
			_brush = null;
			TerrainCell[] array = _working.Keys.ToArray();
			foreach (TerrainCell terrainCell in array)
			{
				_working.Remove(terrainCell);
				Touch(terrainCell);
			}
		}
	}

	private TerrainCellEdit? Working(TerrainCell cell)
	{
		if (_working.TryGetValue(cell, out TerrainCellEdit value))
		{
			return value;
		}
		if (Base(cell) == null)
		{
			return null;
		}
		TerrainCellEdit terrainCellEdit = (_committed.TryGetValue(cell, out (string, TerrainCellEdit) value2) ? value2.Item2.Clone() : new TerrainCellEdit
		{
			Cell = cell
		});
		_working[cell] = terrainCellEdit;
		return terrainCellEdit;
	}

	public IReadOnlyCollection<TerrainCell> Stamp(Vector2 centre, float amount = 1f)
	{
		TerrainBrush brush = _brush;
		if ((object)brush == null)
		{
			throw new InvalidOperationException("Begin a stroke first.");
		}
		if (!float.IsFinite(centre.X) || !float.IsFinite(centre.Y) || !float.IsFinite(amount) || amount <= 0f)
		{
			return Array.Empty<TerrainCell>();
		}
		HashSet<TerrainCell> hashSet = new HashSet<TerrainCell>();
		switch (brush.Kind)
		{
		case TerrainBrushKind.Hole:
			StampHoles(brush, centre, hashSet);
			break;
		case TerrainBrushKind.Paint:
			StampPaint(brush, centre, amount, hashSet);
			break;
		case TerrainBrushKind.Restore:
			StampHeights(brush, centre, amount, hashSet);
			StampHoles(brush with
			{
				Erase = true
			}, centre, hashSet);
			StampPaint(brush, centre, amount, hashSet);
			StampPlants(brush with
			{
				Erase = true
			}, centre, hashSet);
			break;
		case TerrainBrushKind.ClearPlants:
			StampPlants(brush, centre, hashSet);
			break;
		case TerrainBrushKind.Erode:
			StampErosion(brush, centre, amount, hashSet);
			break;
		case TerrainBrushKind.Ramp:
			StampRamp(brush, centre, hashSet);
			break;
		default:
			StampHeights(brush, centre, amount, hashSet);
			break;
		}
		foreach (TerrainCell item in hashSet)
		{
			Touch(item);
		}
		return hashSet;
	}

	private void StampHeights(TerrainBrush brush, Vector2 centre, float amount, HashSet<TerrainCell> changed)
	{
		float radius = brush.Radius;
		int num = ((brush.Kind == TerrainBrushKind.Smooth) ? Math.Clamp((int)MathF.Round(radius / 6f / 0.5f), 2, 24) : 0);
		long num2 = (long)MathF.Floor((centre.X - radius) / 0.5f);
		long num3 = (long)MathF.Ceiling((centre.X + radius) / 0.5f);
		long num4 = (long)MathF.Floor((centre.Y - radius) / 0.5f);
		long num5 = (long)MathF.Ceiling((centre.Y + radius) / 0.5f);
		int num6 = (int)(num3 - num2 + 1);
		int num7 = (int)(num5 - num4 + 1);
		if ((long)num6 * (long)num7 > 4000000)
		{
			return;
		}
		int num8 = num6 + 2 * num;
		int num9 = num7 + 2 * num;
		float[] array = new float[num8 * num9];
		for (int i = 0; i < num9; i++)
		{
			for (int j = 0; j < num8; j++)
			{
				array[i * num8 + j] = UserLatticeHeight(num2 - num + j, num4 - num + i) ?? float.NaN;
			}
		}
		float[] array2 = ((num > 0) ? BoxBlur(array, num8, num9, num) : null);
		List<(long, long, float)> list = new List<(long, long, float)>();
		for (int k = 0; k < num7; k++)
		{
			for (int l = 0; l < num6; l++)
			{
				long num10 = num2 + l;
				long num11 = num4 + k;
				Vector2 value = new Vector2((float)num10 * 0.5f, (float)num11 * 0.5f);
				float num12 = brush.Falloff(Vector2.Distance(value, centre));
				if (num12 <= 0f)
				{
					continue;
				}
				float num13 = array[(k + num) * num8 + l + num];
				if (float.IsNaN(num13))
				{
					continue;
				}
				float? num14 = UserLatticeDelta(num10, num11);
				if (!num14.HasValue)
				{
					continue;
				}
				float valueOrDefault = num14.GetValueOrDefault();
				float num15;
				switch (brush.Kind)
				{
				case TerrainBrushKind.Raise:
					num15 = (float)((!brush.Erase) ? 1 : (-1)) * brush.Strength * amount * num12;
					break;
				case TerrainBrushKind.Lower:
					num15 = (float)(brush.Erase ? 1 : (-1)) * brush.Strength * amount * num12;
					break;
				case TerrainBrushKind.Smooth:
					num15 = (float.IsNaN(array2[(k + num) * num8 + l + num]) ? 0f : ((array2[(k + num) * num8 + l + num] - num13) * Math.Clamp(brush.Strength * amount * num12, 0f, 1f)));
					break;
				case TerrainBrushKind.Flatten:
				{
					num14 = _flattenTarget;
					float num16;
					if (num14.HasValue)
					{
						float valueOrDefault2 = num14.GetValueOrDefault();
						num16 = (valueOrDefault2 - num13) * Math.Clamp(brush.Strength * amount * num12, 0f, 1f);
					}
					else
					{
						num16 = 0f;
					}
					num15 = num16;
					break;
				}
				case TerrainBrushKind.Mountain:
					num15 = brush.Strength * amount * num12 * (0.25f + 0.75f * TerrainNoise.Ridged(value.X / brush.NoiseScale, value.Y / brush.NoiseScale, brush.Seed));
					break;
				case TerrainBrushKind.Roughen:
					num15 = brush.Strength * amount * num12 * (TerrainNoise.Fbm(value.X / brush.NoiseScale, value.Y / brush.NoiseScale, brush.Seed) - 0.5f) * 2f;
					break;
				case TerrainBrushKind.Restore:
					num15 = (0f - valueOrDefault) * Math.Clamp(brush.Strength * amount * num12, 0f, 1f);
					break;
				case TerrainBrushKind.Terrace:
					num15 = (TerrainBrush.Terraced(num13, brush.NoiseScale) - num13) * Math.Clamp(brush.Strength * amount * num12, 0f, 1f);
					break;
				default:
					num15 = 0f;
					break;
				}
				float num17 = num15;
				if (num17 != 0f && float.IsFinite(num17))
				{
					list.Add((num10, num11, valueOrDefault + num17));
				}
			}
		}
		foreach (var (gx, gy, num18) in list)
		{
			foreach (var item4 in Holders(gx, gy))
			{
				TerrainCell item = item4.Cell;
				int item2 = item4.X;
				int item3 = item4.Y;
				TerrainCellEdit terrainCellEdit = Working(item);
				if (terrainCellEdit != null)
				{
					TerrainCellEdit terrainCellEdit2 = terrainCellEdit;
					(terrainCellEdit2.Height ?? (terrainCellEdit2.Height = new float[66049]))[TerrainBase.Index(item2, item3)] = num18;
					changed.Add(item);
				}
			}
		}
	}

	private static float[] BoxBlur(float[] source, int width, int height, int radius)
	{
		float[] array = new float[source.Length];
		for (int i = 0; i < height; i++)
		{
			for (int j = 0; j < width; j++)
			{
				float num = 0f;
				int num2 = 0;
				for (int k = Math.Max(0, j - radius); k <= Math.Min(width - 1, j + radius); k++)
				{
					if (!float.IsNaN(source[i * width + k]))
					{
						num += source[i * width + k];
						num2++;
					}
				}
				array[i * width + j] = ((num2 > 0) ? (num / (float)num2) : float.NaN);
			}
		}
		float[] array2 = new float[source.Length];
		for (int l = 0; l < height; l++)
		{
			for (int m = 0; m < width; m++)
			{
				float num3 = 0f;
				int num4 = 0;
				for (int n = Math.Max(0, l - radius); n <= Math.Min(height - 1, l + radius); n++)
				{
					if (!float.IsNaN(array[n * width + m]))
					{
						num3 += array[n * width + m];
						num4++;
					}
				}
				array2[l * width + m] = ((num4 > 0) ? (num3 / (float)num4) : float.NaN);
			}
		}
		return array2;
	}

	private void StampHoles(TerrainBrush brush, Vector2 centre, HashSet<TerrainCell> changed)
	{
		float radius = brush.Radius;
		foreach (TerrainCell item in TerrainCell.Covering(centre, radius))
		{
			TerrainBase terrainBase = Base(item);
			if (terrainBase == null)
			{
				continue;
			}
			Vector2 minimum = item.Minimum;
			int num = Math.Max(0, (int)MathF.Floor(centre.X - radius - minimum.X));
			int num2 = Math.Min(127, (int)MathF.Floor(centre.X + radius - minimum.X));
			int num3 = Math.Max(0, (int)MathF.Floor(centre.Y - radius - minimum.Y));
			int num4 = Math.Min(127, (int)MathF.Floor(centre.Y + radius - minimum.Y));
			TerrainCellEdit terrainCellEdit = null;
			for (int i = num3; i <= num4; i++)
			{
				for (int j = num; j <= num2; j++)
				{
					if (!(Vector2.Distance(minimum + new Vector2((float)j + 0.5f, (float)i + 0.5f), centre) > radius) && terrainBase.Covered[i * 128 + j])
					{
						if (terrainCellEdit == null)
						{
							terrainCellEdit = Working(item);
						}
						if (terrainCellEdit == null)
						{
							break;
						}
						bool[]? holes = terrainCellEdit.Holes;
						if ((holes != null && holes[i * 128 + j]) != !brush.Erase)
						{
							TerrainCellEdit terrainCellEdit2 = terrainCellEdit;
							(terrainCellEdit2.Holes ?? (terrainCellEdit2.Holes = new bool[16384]))[i * 128 + j] = !brush.Erase;
							changed.Add(item);
						}
					}
				}
			}
		}
	}

	private static int PaintSize(float span)
	{
		return Math.Clamp((int)MathF.Round(span / 0.5f), 8, 1024);
	}

	private void StampPaint(TerrainBrush brush, Vector2 centre, float amount, HashSet<TerrainCell> changed)
	{
		float radius = brush.Radius;
		foreach (TerrainCell item in TerrainCell.Covering(centre, radius + 8f))
		{
			TerrainBase terrainBase = Base(item);
			if (terrainBase == null)
			{
				continue;
			}
			Vector2 vector = centre - item.Centre;
			float num = terrainBase.UvSpan / 2f;
			if (MathF.Abs(vector.X) > num + radius || MathF.Abs(vector.Y) > num + radius)
			{
				continue;
			}
			TerrainCellEdit terrainCellEdit = Working(item);
			if (terrainCellEdit == null)
			{
				continue;
			}
			int num2 = PaintSize(terrainBase.UvSpan);
			TerrainPaintEdit paint = terrainCellEdit.Paint;
			TerrainPaintLayers terrainPaintLayers = ((paint == null) ? terrainBase.Paint.Resample(num2, num2) : paint.Resolve(terrainBase));
			if (brush.Kind == TerrainBrushKind.Paint && brush.Layer >= terrainPaintLayers.Count)
			{
				List<byte[]> list = terrainPaintLayers.Layers.ToList();
				while (list.Count <= brush.Layer)
				{
					list.Add(new byte[terrainPaintLayers.Width * terrainPaintLayers.Height]);
				}
				terrainPaintLayers = new TerrainPaintLayers
				{
					Width = terrainPaintLayers.Width,
					Height = terrainPaintLayers.Height,
					Span = terrainPaintLayers.Span,
					Layers = list.ToArray()
				};
			}
			TerrainPaintLayers terrainPaintLayers2 = ((brush.Kind == TerrainBrushKind.Restore) ? terrainBase.Paint.Resample(terrainPaintLayers.Width, terrainPaintLayers.Height) : null);
			Vector2 vector2 = terrainPaintLayers.PixelOf(vector - new Vector2(radius));
			Vector2 vector3 = terrainPaintLayers.PixelOf(vector + new Vector2(radius));
			int num3 = Math.Max(0, (int)MathF.Floor(Math.Min(vector2.X, vector3.X)));
			int num4 = Math.Min(terrainPaintLayers.Width - 1, (int)MathF.Ceiling(Math.Max(vector2.X, vector3.X)));
			int num5 = Math.Max(0, (int)MathF.Floor(Math.Min(vector2.Y, vector3.Y)));
			int num6 = Math.Min(terrainPaintLayers.Height - 1, (int)MathF.Ceiling(Math.Max(vector2.Y, vector3.Y)));
			bool flag = false;
			for (int i = num5; i <= num6; i++)
			{
				for (int j = num3; j <= num4; j++)
				{
					Vector2 vector4 = item.Centre + terrainPaintLayers.LocalOf(j, i);
					float num7 = Math.Clamp(brush.Falloff(Vector2.Distance(vector4, centre)) * Math.Clamp(brush.Strength, 0f, 1f) * amount, 0f, 1f);
					if (num7 > 0f && brush.PaintSlope != 0f && brush.Kind == TerrainBrushKind.Paint)
					{
						num7 *= brush.SlopeWeight(SlopeAt(vector4));
					}
					if (num7 <= 0f)
					{
						continue;
					}
					int num8 = i * terrainPaintLayers.Width + j;
					if (terrainPaintLayers2 != null)
					{
						for (int k = 0; k < terrainPaintLayers.Count; k++)
						{
							byte b = (byte)((k < terrainPaintLayers2.Count) ? terrainPaintLayers2.Layers[k][num8] : 0);
							terrainPaintLayers.Layers[k][num8] = (byte)MathF.Round(float.Lerp((int)terrainPaintLayers.Layers[k][num8], (int)b, num7));
						}
					}
					else if (brush.Erase)
					{
						if (brush.Layer > 0)
						{
							terrainPaintLayers.Layers[brush.Layer][num8] = (byte)MathF.Round((float)(int)terrainPaintLayers.Layers[brush.Layer][num8] * (1f - num7));
						}
					}
					else
					{
						if (brush.Layer > 0)
						{
							terrainPaintLayers.Layers[brush.Layer][num8] = (byte)MathF.Round(float.Lerp((int)terrainPaintLayers.Layers[brush.Layer][num8], 255f, num7));
						}
						for (int l = brush.Layer + 1; l < terrainPaintLayers.Count; l++)
						{
							terrainPaintLayers.Layers[l][num8] = (byte)MathF.Round((float)(int)terrainPaintLayers.Layers[l][num8] * (1f - num7));
						}
					}
					flag = true;
				}
			}
			if (flag)
			{
				terrainCellEdit.Paint = new TerrainPaintEdit
				{
					Width = terrainPaintLayers.Width,
					Height = terrainPaintLayers.Height,
					Span = terrainPaintLayers.Span,
					Layers = terrainPaintLayers.Layers.Select((byte[] result) => result).ToArray()
				};
				changed.Add(item);
			}
		}
	}

	public float SlopeAt(Vector2 position)
	{
		float? num = HeightAt(position + new Vector2(0.5f, 0f));
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			num = HeightAt(position - new Vector2(0.5f, 0f));
			if (num.HasValue)
			{
				float valueOrDefault2 = num.GetValueOrDefault();
				num = HeightAt(position + new Vector2(0f, 0.5f));
				if (num.HasValue)
				{
					float valueOrDefault3 = num.GetValueOrDefault();
					num = HeightAt(position - new Vector2(0f, 0.5f));
					if (num.HasValue)
					{
						float valueOrDefault4 = num.GetValueOrDefault();
						float num2 = (valueOrDefault - valueOrDefault2) / 1f;
						float num3 = (valueOrDefault3 - valueOrDefault4) / 1f;
						return MathF.Atan(MathF.Sqrt(num2 * num2 + num3 * num3)) * 180f / (float)Math.PI;
					}
				}
			}
		}
		return 0f;
	}

	public bool PlantsCleared(Vector2 position)
	{
		TerrainCell cell = TerrainCell.At(position);
		bool[] array = Effective(cell)?.NoPlants;
		if (array == null)
		{
			return false;
		}
		Vector2 vector = position - cell.Minimum;
		int num = Math.Clamp((int)vector.X, 0, 127);
		int num2 = Math.Clamp((int)vector.Y, 0, 127);
		return array[num2 * 128 + num];
	}

	private void StampPlants(TerrainBrush brush, Vector2 centre, HashSet<TerrainCell> changed)
	{
		float radius = brush.Radius;
		foreach (TerrainCell item in TerrainCell.Covering(centre, radius))
		{
			if (Base(item) == null)
			{
				continue;
			}
			Vector2 minimum = item.Minimum;
			int num = Math.Max(0, (int)MathF.Floor(centre.X - radius - minimum.X));
			int num2 = Math.Min(127, (int)MathF.Floor(centre.X + radius - minimum.X));
			int num3 = Math.Max(0, (int)MathF.Floor(centre.Y - radius - minimum.Y));
			int num4 = Math.Min(127, (int)MathF.Floor(centre.Y + radius - minimum.Y));
			TerrainCellEdit terrainCellEdit = null;
			for (int i = num3; i <= num4; i++)
			{
				for (int j = num; j <= num2; j++)
				{
					if (!(Vector2.Distance(minimum + new Vector2((float)j + 0.5f, (float)i + 0.5f), centre) > radius))
					{
						if (terrainCellEdit == null)
						{
							terrainCellEdit = Working(item);
						}
						if (terrainCellEdit == null)
						{
							break;
						}
						bool[]? noPlants = terrainCellEdit.NoPlants;
						if ((noPlants != null && noPlants[i * 128 + j]) != !brush.Erase && (!brush.Erase || terrainCellEdit.NoPlants != null))
						{
							TerrainCellEdit terrainCellEdit2 = terrainCellEdit;
							(terrainCellEdit2.NoPlants ?? (terrainCellEdit2.NoPlants = new bool[16384]))[i * 128 + j] = !brush.Erase;
							changed.Add(item);
						}
					}
				}
			}
		}
	}

	private float? CommittedLatticeHeight(long gx, long gy)
	{
		foreach (var item4 in Holders(gx, gy))
		{
			TerrainCell item = item4.Cell;
			int item2 = item4.X;
			int item3 = item4.Y;
			TerrainBase terrainBase = Base(item);
			if (terrainBase == null)
			{
				continue;
			}
			float num = terrainBase.VisualAt(item2, item3);
			if (float.IsNaN(num))
			{
				continue;
			}
			float num2;
			if (_committed.TryGetValue(item, out (string, TerrainCellEdit) value))
			{
				float[] height = value.Item2.Height;
				if (height != null)
				{
					num2 = height[TerrainBase.Index(item2, item3)];
					goto IL_007f;
				}
			}
			num2 = 0f;
			goto IL_007f;
			IL_007f:
			return num + num2;
		}
		return null;
	}

	private float? CommittedHeightAt(Vector2 position)
	{
		float num = position.X / 0.5f;
		float num2 = position.Y / 0.5f;
		long num3 = (long)MathF.Floor(num);
		long num4 = (long)MathF.Floor(num2);
		float amount = num - (float)num3;
		float amount2 = num2 - (float)num4;
		float? num5 = CommittedLatticeHeight(num3, num4);
		if (num5.HasValue)
		{
			float valueOrDefault = num5.GetValueOrDefault();
			num5 = CommittedLatticeHeight(num3 + 1, num4);
			if (num5.HasValue)
			{
				float valueOrDefault2 = num5.GetValueOrDefault();
				num5 = CommittedLatticeHeight(num3, num4 + 1);
				if (num5.HasValue)
				{
					float valueOrDefault3 = num5.GetValueOrDefault();
					num5 = CommittedLatticeHeight(num3 + 1, num4 + 1);
					if (num5.HasValue)
					{
						float valueOrDefault4 = num5.GetValueOrDefault();
						return float.Lerp(float.Lerp(valueOrDefault, valueOrDefault2, amount), float.Lerp(valueOrDefault3, valueOrDefault4, amount), amount2);
					}
				}
			}
		}
		return null;
	}

	private void StampRamp(TerrainBrush brush, Vector2 end, HashSet<TerrainCell> changed)
	{
		foreach (TerrainCell rampCell in _rampCells)
		{
			if (!_working.TryGetValue(rampCell, out TerrainCellEdit value))
			{
				continue;
			}
			TerrainCellEdit terrainCellEdit = value;
			object height2;
			if (_committed.TryGetValue(rampCell, out (string, TerrainCellEdit) value2))
			{
				float[] height = value2.Item2.Height;
				if (height != null)
				{
					height2 = (float[])height.Clone();
					goto IL_005d;
				}
			}
			height2 = null;
			goto IL_005d;
			IL_005d:
			terrainCellEdit.Height = (float[]?)height2;
			changed.Add(rampCell);
		}
		_rampCells.Clear();
		Vector2 rampStart = _rampStart;
		float? rampStartHeight = _rampStartHeight;
		if (!rampStartHeight.HasValue)
		{
			return;
		}
		float valueOrDefault = rampStartHeight.GetValueOrDefault();
		if (Vector2.Distance(rampStart, end) < 0.5f)
		{
			return;
		}
		rampStartHeight = CommittedHeightAt(end);
		if (!rampStartHeight.HasValue)
		{
			return;
		}
		float valueOrDefault2 = rampStartHeight.GetValueOrDefault();
		float radius = brush.Radius;
		float num = Math.Clamp(brush.Strength, 0f, 1f);
		Vector2 vector = end - rampStart;
		float num2 = vector.LengthSquared();
		long num3 = (long)MathF.Floor((MathF.Min(rampStart.X, end.X) - radius) / 0.5f);
		long num4 = (long)MathF.Ceiling((MathF.Max(rampStart.X, end.X) + radius) / 0.5f);
		long num5 = (long)MathF.Floor((MathF.Min(rampStart.Y, end.Y) - radius) / 0.5f);
		long num6 = (long)MathF.Ceiling((MathF.Max(rampStart.Y, end.Y) + radius) / 0.5f);
		if ((num4 - num3 + 1) * (num6 - num5 + 1) > 4000000)
		{
			return;
		}
		for (long num7 = num5; num7 <= num6; num7++)
		{
			for (long num8 = num3; num8 <= num4; num8++)
			{
				Vector2 vector2 = new Vector2((float)num8 * 0.5f, (float)num7 * 0.5f);
				float num9 = Math.Clamp(Vector2.Dot(vector2 - rampStart, vector) / num2, 0f, 1f);
				float num10 = brush.Falloff(Vector2.Distance(vector2, rampStart + vector * num9)) * num;
				if (num10 <= 0f)
				{
					continue;
				}
				rampStartHeight = CommittedLatticeHeight(num8, num7);
				if (!rampStartHeight.HasValue)
				{
					continue;
				}
				float valueOrDefault3 = rampStartHeight.GetValueOrDefault();
				float num11 = float.Lerp(valueOrDefault, valueOrDefault2, num9);
				foreach (var item4 in Holders(num8, num7))
				{
					TerrainCell item = item4.Cell;
					int item2 = item4.X;
					int item3 = item4.Y;
					TerrainCellEdit terrainCellEdit2 = Working(item);
					if (terrainCellEdit2 == null)
					{
						continue;
					}
					TerrainCellEdit terrainCellEdit3 = terrainCellEdit2;
					float[]? obj = terrainCellEdit3.Height ?? (terrainCellEdit3.Height = new float[66049]);
					float num12;
					if (_committed.TryGetValue(item, out (string, TerrainCellEdit) value3))
					{
						float[] height3 = value3.Item2.Height;
						if (height3 != null)
						{
							num12 = height3[TerrainBase.Index(item2, item3)];
							goto IL_02ee;
						}
					}
					num12 = 0f;
					goto IL_02ee;
					IL_02ee:
					float num13 = num12;
					obj[TerrainBase.Index(item2, item3)] = num13 + (num11 - valueOrDefault3) * num10;
					_rampCells.Add(item);
					changed.Add(item);
				}
			}
		}
	}

	private void StampErosion(TerrainBrush brush, Vector2 centre, float amount, HashSet<TerrainCell> changed)
	{
		float radius = brush.Radius;
		long num = (long)MathF.Floor((centre.X - radius) / 0.5f) - 6;
		long num2 = (long)MathF.Ceiling((centre.X + radius) / 0.5f) + 6;
		long num3 = (long)MathF.Floor((centre.Y - radius) / 0.5f) - 6;
		long num4 = (long)MathF.Ceiling((centre.Y + radius) / 0.5f) + 6;
		int w = (int)(num2 - num + 1);
		int num5 = (int)(num4 - num3 + 1);
		if ((long)w * (long)num5 > 2000000)
		{
			return;
		}
		float[] heights = new float[w * num5];
		for (int i = 0; i < num5; i++)
		{
			for (int j = 0; j < w; j++)
			{
				heights[i * w + j] = UserLatticeHeight(num + j, num3 + i) ?? float.NaN;
			}
		}
		float[] array = (float[])heights.Clone();
		int num6 = Math.Clamp((int)MathF.Round((float)Math.PI * radius * radius / 0.25f * 0.15f * Math.Clamp(brush.Strength, 0f, 1f) * amount), 1, 40000);
		Random random = new Random(_erosionSeed++);
		int num7 = Math.Clamp((int)(radius / 0.5f * 1.5f), 30, 240);
		int num8 = Math.Clamp((int)MathF.Round(radius / 12f / 0.5f), 2, 8);
		List<(int, float)> list = new List<(int, float)>();
		float num9 = 0f;
		for (int k = -num8; k <= num8; k++)
		{
			for (int l = -num8; l <= num8; l++)
			{
				float num10 = (float)num8 + 0.5f - MathF.Sqrt(l * l + k * k);
				if (num10 > 0f)
				{
					list.Add((k * w + l, num10));
					num9 += num10;
				}
			}
		}
		for (int m = 0; m < num6; m++)
		{
			float x = random.NextSingle() * ((float)Math.PI * 2f);
			float num11 = radius * MathF.Sqrt(random.NextSingle());
			float num12 = (centre.X + MathF.Cos(x) * num11) / 0.5f - (float)num;
			float num13 = (centre.Y + MathF.Sin(x) * num11) / 0.5f - (float)num3;
			float num14 = 0f;
			float num15 = 0f;
			float num16 = 1f;
			float num17 = 1f;
			float num18 = 0f;
			for (int n = 0; n < num7; n++)
			{
				int num19 = (int)num12;
				int num20 = (int)num13;
				if (num19 < num8 || num20 < num8 || num19 >= w - 1 - num8 || num20 >= num5 - 1 - num8)
				{
					break;
				}
				float num21 = num12 - (float)num19;
				float num22 = num13 - (float)num20;
				int num23 = num20 * w + num19;
				float num24 = heights[num23];
				float num25 = heights[num23 + 1];
				float num26 = heights[num23 + w];
				float num27 = heights[num23 + w + 1];
				if (float.IsNaN(num24 + num25 + num26 + num27))
				{
					break;
				}
				float num28 = (num25 - num24) * (1f - num22) + (num27 - num26) * num22;
				float num29 = (num26 - num24) * (1f - num21) + (num27 - num25) * num21;
				float num30 = float.Lerp(float.Lerp(num24, num25, num21), float.Lerp(num26, num27, num21), num22);
				num14 = num14 * 0.1f - num28 * 0.9f;
				num15 = num15 * 0.1f - num29 * 0.9f;
				float num31 = MathF.Sqrt(num14 * num14 + num15 * num15);
				if (num31 < 1E-06f)
				{
					break;
				}
				num14 /= num31;
				num15 /= num31;
				float num32 = num12 + num14;
				float num33 = num13 + num15;
				if (num32 < 1f || num33 < 1f || num32 >= (float)(w - 2) || num33 >= (float)(num5 - 2))
				{
					break;
				}
				float num34 = At(num32, num33);
				if (float.IsNaN(num34))
				{
					break;
				}
				float num35 = num34 - num30;
				float num36 = MathF.Max((0f - num35) * num16 * num17 * 6f, 0.01f);
				float num37;
				if (num18 > num36 || num35 > 0f)
				{
					num37 = ((num35 > 0f) ? MathF.Min(num35, num18) : ((num18 - num36) * 0.2f));
					num18 -= num37;
				}
				else
				{
					num37 = 0f - MathF.Min((num36 - num18) * 0.3f, 0f - num35);
					num18 -= num37;
				}
				foreach (var (num38, num39) in list)
				{
					if (!float.IsNaN(heights[num23 + num38]))
					{
						heights[num23 + num38] += num37 * num39 / num9;
					}
				}
				num16 = MathF.Min(MathF.Sqrt(MathF.Max(0f, num16 * num16 - num35 * 4f)), 12f);
				num17 *= 0.99f;
				num12 = num32;
				num13 = num33;
			}
		}
		float[] array2 = new float[w * num5];
		for (int num40 = 0; num40 < array2.Length; num40++)
		{
			array2[num40] = ((float.IsNaN(heights[num40]) || float.IsNaN(array[num40])) ? float.NaN : (heights[num40] - array[num40]));
		}
		array2 = BoxBlur(array2, w, num5, 1);
		List<(long, long, float)> list2 = new List<(long, long, float)>();
		for (int num41 = 6; num41 < num5 - 6; num41++)
		{
			for (int num42 = 6; num42 < w - 6; num42++)
			{
				float num43 = array2[num41 * w + num42];
				if (!float.IsFinite(num43) || MathF.Abs(num43) < 0.0001f)
				{
					continue;
				}
				long num44 = num + num42;
				long num45 = num3 + num41;
				float num46 = brush.Falloff(Vector2.Distance(new Vector2((float)num44 * 0.5f, (float)num45 * 0.5f), centre));
				if (!(num46 <= 0f))
				{
					float? num47 = UserLatticeDelta(num44, num45);
					if (num47.HasValue)
					{
						float valueOrDefault = num47.GetValueOrDefault();
						list2.Add((num44, num45, valueOrDefault + num43 * num46));
					}
				}
			}
		}
		foreach (var (gx, gy, num48) in list2)
		{
			foreach (var item4 in Holders(gx, gy))
			{
				TerrainCell item = item4.Cell;
				int item2 = item4.X;
				int item3 = item4.Y;
				TerrainCellEdit terrainCellEdit = Working(item);
				if (terrainCellEdit != null)
				{
					TerrainCellEdit terrainCellEdit2 = terrainCellEdit;
					(terrainCellEdit2.Height ?? (terrainCellEdit2.Height = new float[66049]))[TerrainBase.Index(item2, item3)] = num48;
					changed.Add(item);
				}
			}
		}
		float At(float px, float py)
		{
			int num49 = (int)px;
			int num50 = (int)py;
			float amount2 = px - (float)num49;
			float amount3 = py - (float)num50;
			int num51 = num50 * w + num49;
			return float.Lerp(float.Lerp(heights[num51], heights[num51 + 1], amount2), float.Lerp(heights[num51 + w], heights[num51 + w + 1], amount2), amount3);
		}
	}

	public IReadOnlyDictionary<string, TerrainCellData?> EndStroke()
	{
		Dictionary<string, TerrainCellData> dictionary = new Dictionary<string, TerrainCellData>();
		if ((object)_brush == null)
		{
			return dictionary;
		}
		_brush = null;
		foreach (var (terrainCell2, terrainCellEdit2) in _working)
		{
			terrainCellEdit2.Normalize(Base(terrainCell2));
			TerrainCellData terrainCellData = (terrainCellEdit2.IsEmpty ? null : terrainCellEdit2.ToData());
			bool flag = _committed.TryGetValue(terrainCell2, out (string, TerrainCellEdit) value);
			if (((object)terrainCellData != null || flag) && (!(((object)terrainCellData != null) & flag) || !(value.Item1 == terrainCellData.Hash)))
			{
				dictionary[terrainCell2.ToString()] = terrainCellData;
				if ((object)terrainCellData == null)
				{
					_committed.Remove(terrainCell2);
				}
				else
				{
					_committed[terrainCell2] = (terrainCellData.Hash, terrainCellEdit2);
				}
			}
		}
		TerrainCell[] array = _working.Keys.ToArray();
		foreach (TerrainCell terrainCell3 in array)
		{
			_working.Remove(terrainCell3);
			Touch(terrainCell3);
		}
		return dictionary;
	}
}
