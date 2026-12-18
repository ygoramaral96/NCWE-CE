using System;
using System.Collections.Generic;
using NCWE.Core.Fx;

namespace NCWE.Studio.Vfx;

internal sealed class VfxDocument
{
	private readonly List<string> _undo = new List<string>();

	private readonly List<string> _redo = new List<string>();

	private string _saved;

	private string? _mergeKey;

	private long _mergeUntil;

	public VfxAsset Asset { get; private set; }

	public VfxSelection Selection { get; private set; } = VfxSelection.Effect;

	public long Revision { get; private set; }

	public long StructureRevision { get; private set; }

	public bool Dirty => Asset.ToJson(indented: false) != _saved;

	public bool CanUndo => _undo.Count > 0;

	public bool CanRedo => _redo.Count > 0;

	public bool IsSaved => Asset.Id.Length > 0;

	public VfxEmitter? SelectedEmitter
	{
		get
		{
			if (Selection.Emitter < 0 || Selection.Emitter >= Asset.Emitters.Count)
			{
				return null;
			}
			return Asset.Emitters[Selection.Emitter];
		}
	}

	public VfxModule? SelectedModule
	{
		get
		{
			if (Selection.Part == VfxPart.Module)
			{
				VfxEmitter selectedEmitter = SelectedEmitter;
				if (selectedEmitter != null && Selection.Index < selectedEmitter.Modules.Count)
				{
					return selectedEmitter.Modules[Selection.Index];
				}
			}
			return null;
		}
	}

	public event Action<bool>? Changed;

	public event Action? SelectionChanged;

	public VfxDocument(VfxAsset asset)
	{
		Asset = asset.Clone();
		_saved = Asset.ToJson(indented: false);
	}

	public void MarkSaved(VfxAsset saved)
	{
		Asset.Id = saved.Id;
		Asset.Created = saved.Created;
		Asset.Modified = saved.Modified;
		_saved = Asset.ToJson(indented: false);
		Revision++;
		Changed?.Invoke(obj: false);
	}

	public void Edit(Action<VfxAsset> change, bool structure = false, string? merge = null)
	{
		string text = Asset.ToJson(indented: false);
		long tickCount = Environment.TickCount64;
		bool flag = merge != null && merge == _mergeKey && tickCount < _mergeUntil && _undo.Count > 0;
		VfxAsset vfxAsset = Asset.Clone();
		change(vfxAsset);
		vfxAsset.Validated();
		if (vfxAsset.ToJson(indented: false) == text)
		{
			return;
		}
		if (!flag)
		{
			_undo.Add(text);
			if (_undo.Count > 200)
			{
				_undo.RemoveAt(0);
			}
		}
		_redo.Clear();
		_mergeKey = merge;
		_mergeUntil = tickCount + 1000;
		Asset = vfxAsset;
		KeepSelection();
		Revision++;
		if (structure)
		{
			StructureRevision++;
		}
		Changed?.Invoke(structure);
	}

	public void Replace(VfxAsset asset)
	{
		VfxAsset next = asset.Clone();
		next.Id = Asset.Id;
		next.Created = Asset.Created;
		Edit((VfxAsset a) =>
		{
			a.Name = next.Name;
			a.Length = next.Length;
			a.Loop = next.Loop;
			a.LoopStart = next.LoopStart;
			a.LoopEnd = next.LoopEnd;
			a.Prewarm = next.Prewarm;
			a.AutoHideDistance = next.AutoHideDistance;
			a.Emitters = next.Emitters;
			a.Lights = next.Lights;
			a.Sounds = next.Sounds;
			a.Source = next.Source;
			a.Notes = next.Notes;
		}, structure: true);
	}

	public bool Undo()
	{
		return Step(_undo, _redo);
	}

	public bool Redo()
	{
		return Step(_redo, _undo);
	}

	private bool Step(List<string> from, List<string> to)
	{
		if (from.Count == 0)
		{
			return false;
		}
		to.Add(Asset.ToJson(indented: false));
		string id = Asset.Id;
		DateTimeOffset created = Asset.Created;
		Asset = VfxAsset.FromJson(from[from.Count - 1]);
		from.RemoveAt(from.Count - 1);
		Asset.Id = id;
		Asset.Created = created;
		_mergeKey = null;
		KeepSelection();
		Revision++;
		StructureRevision++;
		Changed?.Invoke(obj: true);
		return true;
	}

	public void Select(VfxSelection selection)
	{
		selection = Valid(selection);
		if (!(selection == Selection))
		{
			Selection = selection;
			SelectionChanged?.Invoke();
		}
	}

	private void KeepSelection()
	{
		VfxSelection vfxSelection = Valid(Selection);
		if (vfxSelection != Selection)
		{
			Selection = vfxSelection;
			SelectionChanged?.Invoke();
		}
	}

	private VfxSelection Valid(VfxSelection s)
	{
		switch (s.Part)
		{
		case VfxPart.Effect:
			return VfxSelection.Effect;
		case VfxPart.Light:
			if (s.Index < 0 || s.Index >= Asset.Lights.Count)
			{
				return VfxSelection.Effect;
			}
			return s;
		case VfxPart.Sound:
			if (s.Index < 0 || s.Index >= Asset.Sounds.Count)
			{
				return VfxSelection.Effect;
			}
			return s;
		default:
			if (s.Emitter < 0 || s.Emitter >= Asset.Emitters.Count)
			{
				if (Asset.Emitters.Count <= 0)
				{
					return VfxSelection.Effect;
				}
				return new VfxSelection(VfxPart.Emitter, Math.Clamp(s.Emitter, 0, Asset.Emitters.Count - 1));
			}
			if (s.Part == VfxPart.Module && (s.Index < 0 || s.Index >= Asset.Emitters[s.Emitter].Modules.Count))
			{
				return new VfxSelection(VfxPart.Emitter, s.Emitter);
			}
			return s;
		}
	}

	public int AddEmitter(VfxEmitter emitter, int at = -1)
	{
		int index = -1;
		Edit((VfxAsset a) =>
		{
			emitter.Name = a.UniqueEmitterName(emitter.Name);
			index = ((at < 0 || at > a.Emitters.Count) ? a.Emitters.Count : at);
			a.Emitters.Insert(index, emitter);
		}, structure: true);
		if (index >= 0)
		{
			Select(new VfxSelection(VfxPart.Emitter, index));
		}
		return index;
	}

	public void RemoveEmitter(int index)
	{
		Edit((VfxAsset a) =>
		{
			if (index >= 0 && index < a.Emitters.Count)
			{
				a.Emitters.RemoveAt(index);
			}
		}, structure: true);
	}

	public int DuplicateEmitter(int index)
	{
		if (index < 0 || index >= Asset.Emitters.Count)
		{
			return -1;
		}
		return AddEmitter(Asset.Emitters[index].Clone(), index + 1);
	}

	public void MoveEmitter(int index, int to)
	{
		Edit((VfxAsset a) =>
		{
			if (index >= 0 && index < a.Emitters.Count)
			{
				VfxEmitter item = a.Emitters[index];
				a.Emitters.RemoveAt(index);
				a.Emitters.Insert(Math.Clamp(to, 0, a.Emitters.Count), item);
			}
		}, structure: true);
	}

	public int AddModule(int emitter, FxModuleKind kind)
	{
		int index = -1;
		Edit((VfxAsset a) =>
		{
			if (emitter >= 0 && emitter < a.Emitters.Count)
			{
				VfxEmitter vfxEmitter = a.Emitters[emitter];
				VfxStage stage = VfxCatalog.Module(kind).Stage;
				int num = vfxEmitter.Modules.FindLastIndex((VfxModule m) => VfxCatalog.Module(m.Kind).Stage == stage);
				index = ((num >= 0) ? (num + 1) : ((stage != VfxStage.Spawn) ? vfxEmitter.Modules.Count : 0));
				vfxEmitter.Modules.Insert(index, new VfxModule(kind));
			}
		}, structure: true);
		if (index >= 0)
		{
			Select(new VfxSelection(VfxPart.Module, emitter, index));
		}
		return index;
	}

	public void RemoveModule(int emitter, int module)
	{
		Edit((VfxAsset a) =>
		{
			if (emitter >= 0 && emitter < a.Emitters.Count && module >= 0 && module < a.Emitters[emitter].Modules.Count)
			{
				a.Emitters[emitter].Modules.RemoveAt(module);
			}
		}, structure: true);
	}

	public void MoveModule(int emitter, int module, int to)
	{
		Edit((VfxAsset a) =>
		{
			if (emitter >= 0 && emitter < a.Emitters.Count)
			{
				List<VfxModule> modules = a.Emitters[emitter].Modules;
				if (module >= 0 && module < modules.Count)
				{
					VfxModule item = modules[module];
					modules.RemoveAt(module);
					modules.Insert(Math.Clamp(to, 0, modules.Count), item);
				}
			}
		}, structure: true);
	}
}
