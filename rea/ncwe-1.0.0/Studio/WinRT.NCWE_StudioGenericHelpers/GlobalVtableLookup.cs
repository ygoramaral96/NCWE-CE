using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ABI.System;
using ABI.System.Collections;
using ABI.System.Collections.Generic;
using ABI.System.Collections.Specialized;
using ABI.System.ComponentModel;

namespace WinRT.NCWE_StudioGenericHelpers;

internal static class GlobalVtableLookup
{
	[ModuleInitializer]
	internal static void InitializeGlobalVtableLookup()
	{
		ComWrappersSupport.RegisterTypeComInterfaceEntriesLookup(LookupVtableEntries);
		ComWrappersSupport.RegisterTypeRuntimeClassNameLookup(LookupRuntimeClassName);
	}

	private static ComWrappers.ComInterfaceEntry[] LookupVtableEntries(System.Type type)
	{
		switch (type.ToString())
		{
		case "NCWE.Formats.PopulationCharacter[]":
		case "NCWE.Core.AuthoredElement[]":
		case "NCWE.Studio.ElementResourceItem[]":
		case "NCWE.Studio.Session.GcWatch.Pause[]":
		case "NCWE.Studio.MainWindow.PuppetChoice[]":
		case "NCWE.Studio.Session.StudioSession.OutlinerItem[]":
		case "NCWE.Studio.MainWindow.PopulationLibraryRow[]":
		case "NCWE.Core.Animation.AnimKey[]":
		case "<anonymous type: System.Int32 generation, System.String kind, System.String reason, System.Int32 count>[]":
		case "NCWE.Core.ScenePlacement[]":
		case "NCWE.Core.PlacementTransform[]":
		case "NCWE.Studio.Session.StudioSession.ZoneView[]":
		case "NCWE.Studio.MainWindow.CrowdProfileRow[]":
		case "<anonymous type: System.String type, System.String kind, System.Double mb, System.Int64 ticks>[]":
		case "NCWE.Core.Animation.AnimAsset[]":
		case "NCWE.Formats.Puppets.NifAnimationOption[]":
		case "NCWE.Studio.MainWindow.PopulationRow[]":
		case "NCWE.Studio.MainWindow.NifPropChoice[]":
		case "NCWE.Core.Navigation.NavZone[]":
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[4]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IList`1[System.Numerics.Vector2]]":
			_ = IList_System_Numerics_Vector2.Initialized;
			_ = IEnumerator_System_Collections_Generic_IList_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerable_System_Numerics_Vector2.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerable_object.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[5]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IList<Vector2>>.IID,
					Vtable = IEnumeratorMethods<IList<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<Vector2>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<object>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.PlacementEdit]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.TrafficLaneState]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.ElevatorDefinition]":
		case "System.Collections.Generic.Dictionary`2[System.String,NCWE.Core.PlacementTransform]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.Terrain.TerrainCellData]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.CrowdProfile]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.Text.Json.Nodes.JsonNode]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,<anonymous type: System.Double avg, System.Double max, System.Int32 n>]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.UInt64,NCWE.Core.MeshAsset]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.UInt64,NCWE.Core.MeshAsset]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,<anonymous type: System.Double avg, System.Double max, System.Int32 n>]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.TrafficLaneState]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.Terrain.TerrainCellData]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.AuthoredElement]":
		case "System.Text.Json.Nodes.JsonObject":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.PlacementEdit]":
		case "System.Collections.Generic.Dictionary`2[System.UInt64,(NCWE.Core.Bounds3 GameBounds, System.Byte Level)`2[NCWE.Core.Bounds3,System.Byte]]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.RoadDefinition]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.UInt64,(NCWE.Core.Bounds3 GameBounds, System.Byte Level)`2[NCWE.Core.Bounds3,System.Byte]]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.AuthoredPlacement]":
		case "System.Collections.Generic.Dictionary`2[System.String,<anonymous type: System.Double avg, System.Double max, System.Int32 n>]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.Int32,(System.Int32, System.String)`2[System.Int32,System.String]]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.UInt64,(NCWE.Core.Bounds3 GameBounds, System.Byte Level)`2[NCWE.Core.Bounds3,System.Byte]]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.AuthoredPlacement]":
		case "System.Collections.Generic.Dictionary`2[System.String,System.String[]]":
		case "System.Collections.Generic.Dictionary`2[System.String,NCWE.Core.TrafficLaneState]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.RoadDefinition]":
		case "System.Collections.Generic.Dictionary`2[System.UInt64,NCWE.Core.MeshAsset]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.PlacementEdit]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.AuthoredElement]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.ProjectMaterial]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.ProjectMaterial]":
		case "System.Text.Json.Nodes.JsonArray":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.ElevatorDefinition]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.String[]]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,System.Text.Json.Nodes.JsonNode]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.PlacementTransform]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.Terrain.TerrainCellData]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.AuthoredElement]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.ProjectMaterial]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.ElevatorDefinition]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.CrowdProfile]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.AuthoredPlacement]":
		case "System.Collections.Generic.Dictionary`2[System.Int32,(System.Int32, System.String)`2[System.Int32,System.String]]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.RoadDefinition]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,System.String[]]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.CrowdProfile]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.PlacementTransform]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.Int32,(System.Int32, System.String)`2[System.Int32,System.String]]":
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[2]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.List`1[(System.String, System.Collections.Generic.List)`2[System.String,System.Collections.Generic.List`1[NCWE.Studio.MainWindow+MaterialChoice]]]":
		case "System.Collections.Generic.List`1[NCWE.Core.RoadDefinition]":
		case "System.Collections.Generic.List`1[(NCWE.Core.Navigation.NavTileKey, NCWE.Core.Navigation.NavTile, NCWE.Core.Navigation.NavTile, System.Boolean)`4[NCWE.Core.Navigation.NavTileKey,NCWE.Core.Navigation.NavTile,NCWE.Core.Navigation.NavTile,System.Boolean]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.AuthoredElement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Session.PrefabLibrary+Entry]":
		case "System.Collections.Generic.List`1[NCWE.Core.MeshEditing.UvSeam]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Session.StudioSession+MarkerIcon]":
		case "System.Collections.Generic.List`1[NCWE.Core.Animation.AnimAsset]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.RoadDefinition]":
		case "System.Collections.Generic.List`1[NCWE.Studio.BookmarkItem]":
		case "System.Collections.Generic.List`1[(System.String, System.String)`2[System.String,System.String]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Session.StudioSession+ElevatorLabel]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Credits.CreditsCatalog+Component]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Audio.StudioAudio+GameSource]":
		case "System.Collections.Generic.List`1[NCWE.Core.AuthoredElement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.LibraryEffectItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.PrefabCard]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Credits.CreditsCatalog+Component]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(System.String, System.Collections.Generic.List)`2[System.String,System.Collections.Generic.List`1[NCWE.Studio.MainWindow+MaterialChoice]]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.ElementResourceItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.ScenePlacement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.AuthoredPlacement]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Viewport.NoteMark]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Audio.StudioAudio+GameSource]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Session.StudioSession+OutlinerItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Session.StudioSession+ElevatorLabel]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.DecalCard]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.MainWindow+MaterialChoice]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Session.PrefabLibrary+Entry]":
		case "System.Collections.Generic.List`1[(System.String k, System.Single)`2[System.String,System.Single]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(NCWE.Core.Animation.RigAnimation Animation, System.Single Time, System.Single Weight)`3[NCWE.Core.Animation.RigAnimation,System.Single,System.Single]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.DecalCard]":
		case "System.Collections.Generic.List`1[NCWE.Studio.LibraryEffectItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.MeshEditing.UvSeam]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Viewport.CollabPeer]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.AuthoredCollision]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(System.String, System.String)`2[System.String,System.String]]":
		case "System.Collections.Generic.List`1[(NCWE.Core.Animation.RigAnimation Animation, System.Single Time, System.Single Weight)`3[NCWE.Core.Animation.RigAnimation,System.Single,System.Single]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.MainWindow+ElevatorLook]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.MainWindow+ElevatorLook]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Text.Json.Nodes.JsonNode]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.ElementResourceItem]":
		case "System.Collections.Generic.List`1[NCWE.Core.AuthoredPlacement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Collections.Generic.KeyValuePair`2[System.String,System.Text.Json.Nodes.JsonNode]]":
		case "System.Collections.Generic.List`1[NCWE.Core.ScenePlacement]":
		case "System.Collections.Generic.List`1[NCWE.Studio.PrefabCard]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Audio.StudioAudio+Source]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Viewport.CollabPeer]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.EntityItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.ElevatorFloor]":
		case "System.Collections.Generic.List`1[NCWE.Studio.EntityItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.McpDiagnostics+Check]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.SourcePlacement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.Animation.AnimAsset]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(NCWE.Core.Navigation.NavTileKey, NCWE.Core.Navigation.NavTile, NCWE.Core.Navigation.NavTile, System.Boolean)`4[NCWE.Core.Navigation.NavTileKey,NCWE.Core.Navigation.NavTile,NCWE.Core.Navigation.NavTile,System.Boolean]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Session.StudioSession+MarkerIcon]":
		case "System.Collections.Generic.List`1[NCWE.Core.AuthoredCollision]":
		case "System.Collections.Generic.List`1[NCWE.Core.ElevatorFloor]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Viewport.NoteMark]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(System.String k, System.Single)`2[System.String,System.Single]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.MainWindow+MaterialChoice]":
		case "System.Collections.Generic.List`1[(System.String Lane, System.Single EntryPosition)`2[System.String,System.Single]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Session.StudioSession+OutlinerItem]":
		case "System.Collections.Generic.List`1[NCWE.Core.SourcePlacement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(System.String Lane, System.Single EntryPosition)`2[System.String,System.Single]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.BookmarkItem]":
		case "System.Collections.Generic.List`1[NCWE.Studio.McpDiagnostics+Check]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Audio.StudioAudio+Source]":
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[4]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Specialized.SingleItemReadOnlyList":
		case "System.Collections.Specialized.ReadOnlyList":
			return new ComWrappers.ComInterfaceEntry[2]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.HashSet`1[System.String]":
			_ = IEnumerable_string.Initialized;
			_ = IEnumerable_char.Initialized;
			_ = IEnumerable_System_Collections_Generic_IEnumerable_char_.Initialized;
			_ = IEnumerable_object.Initialized;
			_ = IEnumerable_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerable_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[6]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<string>.IID,
					Vtable = IEnumerableMethods<string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable<char>>.IID,
					Vtable = IEnumerableMethods<IEnumerable<char>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable<object>>.IID,
					Vtable = IEnumerableMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable>.IID,
					Vtable = IEnumerableMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.List`1[System.String]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.String]":
			_ = IList_string.Initialized;
			_ = IReadOnlyList_string.Initialized;
			_ = IEnumerable_char.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IEnumerable_char_.Initialized;
			_ = IEnumerable_object.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IReadOnlyList_System_Collections_IEnumerable.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_string.Initialized;
			_ = IEnumerable_System_Collections_Generic_IEnumerable_char_.Initialized;
			_ = IEnumerable_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerable_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[13]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods<string>.IID,
					Vtable = IListMethods<string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<string>.IID,
					Vtable = IReadOnlyListMethods<string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable<char>>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable<char>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable<object>>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<string>.IID,
					Vtable = IEnumerableMethods<string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable<char>>.IID,
					Vtable = IEnumerableMethods<IEnumerable<char>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable<object>>.IID,
					Vtable = IEnumerableMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable>.IID,
					Vtable = IEnumerableMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Numerics.Vector3[]":
			_ = IList_System_Numerics_Vector3.Initialized;
			_ = IReadOnlyList_System_Numerics_Vector3.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_System_Numerics_Vector3.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[7]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods<Vector3>.IID,
					Vtable = IListMethods<Vector3>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<Vector3>.IID,
					Vtable = IReadOnlyListMethods<Vector3>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<Vector3>.IID,
					Vtable = IEnumerableMethods<Vector3>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.List`1[NCWE.Studio.LibrarySoundItem]":
		case "System.Collections.Generic.List`1[NCWE.Studio.LibraryNavItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.LibrarySoundItem]":
		case "System.Collections.Generic.List`1[NCWE.Studio.LibraryItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.OutlinerRow]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.LibraryItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.LibraryNavItem]":
			_ = IReadOnlyList_System_ComponentModel_INotifyPropertyChanged.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_System_ComponentModel_INotifyPropertyChanged.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[6]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<INotifyPropertyChanged>.IID,
					Vtable = IReadOnlyListMethods<INotifyPropertyChanged>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<INotifyPropertyChanged>.IID,
					Vtable = IEnumerableMethods<INotifyPropertyChanged>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.KeyValuePair`2[System.String,System.UInt64]]":
			_ = KeyValuePair_string_ulong.Initialized;
			_ = IEnumerator_System_Collections_Generic_KeyValuePair_string__ulong_.Initialized;
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<System.Collections.Generic.KeyValuePair<string, ulong>>.IID,
					Vtable = IEnumeratorMethods<System.Collections.Generic.KeyValuePair<string, ulong>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.String]":
			_ = IEnumerator_string.Initialized;
			_ = IEnumerable_char.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_char_.Initialized;
			_ = IEnumerable_object.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[6]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<string>.IID,
					Vtable = IEnumeratorMethods<string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<char>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<char>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<object>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IEnumerable`1[System.Numerics.Vector2]]":
			_ = IEnumerable_System_Numerics_Vector2.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<Vector2>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IEnumerable`1[System.Object]]":
			_ = IEnumerable_object.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<object>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.IList]":
			_ = IEnumerator_System_Collections_IList.Initialized;
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IList>.IID,
					Vtable = IEnumeratorMethods<IList>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.List`1[System.Numerics.Vector3]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Numerics.Vector3]":
			_ = IList_System_Numerics_Vector3.Initialized;
			_ = IReadOnlyList_System_Numerics_Vector3.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_System_Numerics_Vector3.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[7]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods<Vector3>.IID,
					Vtable = IListMethods<Vector3>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<Vector3>.IID,
					Vtable = IReadOnlyListMethods<Vector3>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<Vector3>.IID,
					Vtable = IEnumerableMethods<Vector3>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.IEnumerable]":
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[2]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Threading.Tasks.Task`1[Microsoft.UI.Xaml.Controls.ContentDialogResult]":
		case "NCWE.Formats.GameAudio.GameSounds":
		case "System.Threading.Tasks.Task`1[(System.Collections.Generic.List, System.Collections.Generic.List, NCWE.Studio.Session.StudioSession.TrafficLaneView[])`3[System.Collections.Generic.List`1[NCWE.Render.DebugLine],System.Collections.Generic.List`1[NCWE.Render.DebugTriangle],NCWE.Studio.Session.StudioSession.TrafficLaneView[]]]":
		case "NCWE.Formats.GameArchiveIndex":
		case "NAudio.Wave.WasapiOut":
		case "System.Threading.Tasks.Task`1[(System.Collections.Generic.List lines, System.Collections.Generic.List fills, System.Boolean)`3[System.Collections.Generic.List`1[NCWE.Render.DebugLine],System.Collections.Generic.List`1[NCWE.Render.DebugTriangle],System.Boolean]]":
			return new ComWrappers.ComInterfaceEntry[1]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Single[]":
			_ = IList_float.Initialized;
			_ = IReadOnlyList_float.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_float.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[7]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods<float>.IID,
					Vtable = IListMethods<float>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<float>.IID,
					Vtable = IReadOnlyListMethods<float>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<float>.IID,
					Vtable = IEnumerableMethods<float>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.Dictionary`2[System.String,System.UInt64]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.UInt64]":
			_ = IDictionary_string_ulong.Initialized;
			_ = IReadOnlyDictionary_string_ulong.Initialized;
			_ = KeyValuePair_string_ulong.Initialized;
			_ = IEnumerable_System_Collections_Generic_KeyValuePair_string__ulong_.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[5]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDictionaryMethods<string, ulong>.IID,
					Vtable = IDictionaryMethods<string, ulong>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyDictionaryMethods<string, ulong>.IID,
					Vtable = IReadOnlyDictionaryMethods<string, ulong>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<System.Collections.Generic.KeyValuePair<string, ulong>>.IID,
					Vtable = IEnumerableMethods<System.Collections.Generic.KeyValuePair<string, ulong>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.ObjectModel.ObservableCollection`1[NCWE.Studio.OutlinerRow]":
			_ = IReadOnlyList_System_ComponentModel_INotifyPropertyChanged.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_System_ComponentModel_INotifyPropertyChanged.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[8]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<INotifyPropertyChanged>.IID,
					Vtable = IReadOnlyListMethods<INotifyPropertyChanged>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<INotifyPropertyChanged>.IID,
					Vtable = IEnumerableMethods<INotifyPropertyChanged>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = INotifyCollectionChangedMethods.IID,
					Vtable = INotifyCollectionChangedMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = INotifyPropertyChangedMethods.IID,
					Vtable = INotifyPropertyChangedMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Numerics.Vector2[]]":
		case "System.Collections.Generic.List`1[System.Numerics.Vector2[]]":
			_ = IReadOnlyList_System_Collections_IList.Initialized;
			_ = IList_System_Numerics_Vector2.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IList_global__System_Numerics_Vector2_.Initialized;
			_ = IReadOnlyList_System_Numerics_Vector2.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IReadOnlyList_global__System_Numerics_Vector2_.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IReadOnlyList_object_.Initialized;
			_ = IEnumerable_System_Numerics_Vector2.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IEnumerable_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerable_object.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IReadOnlyList_System_Collections_IEnumerable.Initialized;
			_ = IEnumerable_System_Collections_IList.Initialized;
			_ = IEnumerable_System_Collections_Generic_IList_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerable_System_Collections_Generic_IReadOnlyList_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerable_System_Collections_Generic_IReadOnlyList_object_.Initialized;
			_ = IEnumerable_System_Collections_Generic_IEnumerable_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerable_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerable_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[18]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IList>.IID,
					Vtable = IReadOnlyListMethods<IList>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IList<Vector2>>.IID,
					Vtable = IReadOnlyListMethods<IList<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IReadOnlyList<Vector2>>.IID,
					Vtable = IReadOnlyListMethods<IReadOnlyList<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IReadOnlyList<object>>.IID,
					Vtable = IReadOnlyListMethods<IReadOnlyList<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable<Vector2>>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable<object>>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IList>.IID,
					Vtable = IEnumerableMethods<IList>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IList<Vector2>>.IID,
					Vtable = IEnumerableMethods<IList<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IReadOnlyList<Vector2>>.IID,
					Vtable = IEnumerableMethods<IReadOnlyList<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IReadOnlyList<object>>.IID,
					Vtable = IEnumerableMethods<IReadOnlyList<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable<Vector2>>.IID,
					Vtable = IEnumerableMethods<IEnumerable<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable<object>>.IID,
					Vtable = IEnumerableMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable>.IID,
					Vtable = IEnumerableMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.ComponentModel.INotifyPropertyChanged]":
			_ = IEnumerator_System_ComponentModel_INotifyPropertyChanged.Initialized;
			return new ComWrappers.ComInterfaceEntry[2]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<INotifyPropertyChanged>.IID,
					Vtable = IEnumeratorMethods<INotifyPropertyChanged>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.KeyValuePair`2[System.String,System.String]]":
			_ = KeyValuePair_string_string.Initialized;
			_ = IEnumerator_System_Collections_Generic_KeyValuePair_string__string_.Initialized;
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<System.Collections.Generic.KeyValuePair<string, string>>.IID,
					Vtable = IEnumeratorMethods<System.Collections.Generic.KeyValuePair<string, string>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.KeyValuePair`2[System.String,System.String]":
			_ = KeyValuePair_string_string.Initialized;
			return new ComWrappers.ComInterfaceEntry[1]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = KeyValuePairMethods<string, string>.IID,
					Vtable = KeyValuePairMethods<string, string>.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Numerics.Vector2]":
			_ = IEnumerator_System_Numerics_Vector2.Initialized;
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<Vector2>.IID,
					Vtable = IEnumeratorMethods<Vector2>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.Dictionary`2[System.String,System.String]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.String]":
			_ = IDictionary_string_string.Initialized;
			_ = IReadOnlyDictionary_string_string.Initialized;
			_ = KeyValuePair_string_string.Initialized;
			_ = IEnumerable_System_Collections_Generic_KeyValuePair_string__string_.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[5]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDictionaryMethods<string, string>.IID,
					Vtable = IDictionaryMethods<string, string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyDictionaryMethods<string, string>.IID,
					Vtable = IReadOnlyDictionaryMethods<string, string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<System.Collections.Generic.KeyValuePair<string, string>>.IID,
					Vtable = IEnumerableMethods<System.Collections.Generic.KeyValuePair<string, string>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.List`1[System.Int32]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Int32]":
			_ = IList_int.Initialized;
			_ = IReadOnlyList_int.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_int.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[7]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods<int>.IID,
					Vtable = IListMethods<int>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<int>.IID,
					Vtable = IReadOnlyListMethods<int>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<int>.IID,
					Vtable = IEnumerableMethods<int>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.String[]":
			_ = IList_string.Initialized;
			_ = IReadOnlyList_string.Initialized;
			_ = IEnumerable_char.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IEnumerable_char_.Initialized;
			_ = IEnumerable_object.Initialized;
			_ = IReadOnlyList_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IReadOnlyList_System_Collections_IEnumerable.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_string.Initialized;
			_ = IEnumerable_System_Collections_Generic_IEnumerable_char_.Initialized;
			_ = IEnumerable_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerable_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[13]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods<string>.IID,
					Vtable = IListMethods<string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<string>.IID,
					Vtable = IReadOnlyListMethods<string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable<char>>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable<char>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable<object>>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<IEnumerable>.IID,
					Vtable = IReadOnlyListMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<string>.IID,
					Vtable = IEnumerableMethods<string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable<char>>.IID,
					Vtable = IEnumerableMethods<IEnumerable<char>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable<object>>.IID,
					Vtable = IEnumerableMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<IEnumerable>.IID,
					Vtable = IEnumerableMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,System.UInt64]":
			_ = IReadOnlyDictionary_string_ulong.Initialized;
			_ = KeyValuePair_string_ulong.Initialized;
			_ = IEnumerable_System_Collections_Generic_KeyValuePair_string__ulong_.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[4]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyDictionaryMethods<string, ulong>.IID,
					Vtable = IReadOnlyDictionaryMethods<string, ulong>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<System.Collections.Generic.KeyValuePair<string, ulong>>.IID,
					Vtable = IEnumerableMethods<System.Collections.Generic.KeyValuePair<string, ulong>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Object]":
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[2]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Int32]":
			_ = IEnumerator_int.Initialized;
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<int>.IID,
					Vtable = IEnumeratorMethods<int>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IEnumerable`1[System.Char]]":
			_ = IEnumerable_char.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_char_.Initialized;
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<char>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<char>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.UInt64,System.String]":
			_ = IReadOnlyDictionary_ulong_string.Initialized;
			_ = KeyValuePair_ulong_string.Initialized;
			_ = IEnumerable_System_Collections_Generic_KeyValuePair_ulong__string_.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[4]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyDictionaryMethods<ulong, string>.IID,
					Vtable = IReadOnlyDictionaryMethods<ulong, string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<System.Collections.Generic.KeyValuePair<ulong, string>>.IID,
					Vtable = IEnumerableMethods<System.Collections.Generic.KeyValuePair<ulong, string>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Single]":
			_ = IEnumerator_float.Initialized;
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<float>.IID,
					Vtable = IEnumeratorMethods<float>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.KeyValuePair`2[System.UInt64,System.String]]":
			_ = KeyValuePair_ulong_string.Initialized;
			_ = IEnumerator_System_Collections_Generic_KeyValuePair_ulong__string_.Initialized;
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<System.Collections.Generic.KeyValuePair<ulong, string>>.IID,
					Vtable = IEnumeratorMethods<System.Collections.Generic.KeyValuePair<ulong, string>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,System.String]":
			_ = IReadOnlyDictionary_string_string.Initialized;
			_ = KeyValuePair_string_string.Initialized;
			_ = IEnumerable_System_Collections_Generic_KeyValuePair_string__string_.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[4]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyDictionaryMethods<string, string>.IID,
					Vtable = IReadOnlyDictionaryMethods<string, string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<System.Collections.Generic.KeyValuePair<string, string>>.IID,
					Vtable = IEnumerableMethods<System.Collections.Generic.KeyValuePair<string, string>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Int32[]":
			_ = IList_int.Initialized;
			_ = IReadOnlyList_int.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_int.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[7]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods<int>.IID,
					Vtable = IListMethods<int>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<int>.IID,
					Vtable = IReadOnlyListMethods<int>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<int>.IID,
					Vtable = IEnumerableMethods<int>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.KeyValuePair`2[System.String,System.UInt64]":
			_ = KeyValuePair_string_ulong.Initialized;
			return new ComWrappers.ComInterfaceEntry[1]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = KeyValuePairMethods<string, ulong>.IID,
					Vtable = KeyValuePairMethods<string, ulong>.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IReadOnlyList`1[System.Object]]":
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerator_System_Collections_Generic_IReadOnlyList_object_.Initialized;
			_ = IEnumerable_object.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[4]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IReadOnlyList<object>>.IID,
					Vtable = IEnumeratorMethods<IReadOnlyList<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<object>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.Dictionary`2[System.UInt64,System.String]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.UInt64,System.String]":
			_ = IDictionary_ulong_string.Initialized;
			_ = IReadOnlyDictionary_ulong_string.Initialized;
			_ = KeyValuePair_ulong_string.Initialized;
			_ = IEnumerable_System_Collections_Generic_KeyValuePair_ulong__string_.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[5]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDictionaryMethods<ulong, string>.IID,
					Vtable = IDictionaryMethods<ulong, string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyDictionaryMethods<ulong, string>.IID,
					Vtable = IReadOnlyDictionaryMethods<ulong, string>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<System.Collections.Generic.KeyValuePair<ulong, string>>.IID,
					Vtable = IEnumerableMethods<System.Collections.Generic.KeyValuePair<ulong, string>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IReadOnlyList`1[System.Numerics.Vector2]]":
			_ = IReadOnlyList_System_Numerics_Vector2.Initialized;
			_ = IEnumerator_System_Collections_Generic_IReadOnlyList_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerable_System_Numerics_Vector2.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_global__System_Numerics_Vector2_.Initialized;
			_ = IEnumerable_object.Initialized;
			_ = IEnumerator_System_Collections_Generic_IEnumerable_object_.Initialized;
			_ = IEnumerator_System_Collections_IEnumerable.Initialized;
			return new ComWrappers.ComInterfaceEntry[5]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IReadOnlyList<Vector2>>.IID,
					Vtable = IEnumeratorMethods<IReadOnlyList<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<Vector2>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<Vector2>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable<object>>.IID,
					Vtable = IEnumeratorMethods<IEnumerable<object>>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<IEnumerable>.IID,
					Vtable = IEnumeratorMethods<IEnumerable>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Numerics.Vector3]":
			_ = IEnumerator_System_Numerics_Vector3.Initialized;
			_ = IEnumerator_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<Vector3>.IID,
					Vtable = IEnumeratorMethods<Vector3>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumeratorMethods<object>.IID,
					Vtable = IEnumeratorMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IDisposableMethods.IID,
					Vtable = IDisposableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.HashSet`1[System.Int32]":
			_ = IEnumerable_int.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[3]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<int>.IID,
					Vtable = IEnumerableMethods<int>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		case "System.Collections.Generic.KeyValuePair`2[System.UInt64,System.String]":
			_ = KeyValuePair_ulong_string.Initialized;
			return new ComWrappers.ComInterfaceEntry[1]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = KeyValuePairMethods<ulong, string>.IID,
					Vtable = KeyValuePairMethods<ulong, string>.AbiToProjectionVftablePtr
				}
			};
		case "System.Numerics.Vector2[]":
			_ = IList_System_Numerics_Vector2.Initialized;
			_ = IReadOnlyList_System_Numerics_Vector2.Initialized;
			_ = IReadOnlyList_object.Initialized;
			_ = IEnumerable_System_Numerics_Vector2.Initialized;
			_ = IEnumerable_object.Initialized;
			return new ComWrappers.ComInterfaceEntry[7]
			{
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods.IID,
					Vtable = IListMethods.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IListMethods<Vector2>.IID,
					Vtable = IListMethods<Vector2>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<Vector2>.IID,
					Vtable = IReadOnlyListMethods<Vector2>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IReadOnlyListMethods<object>.IID,
					Vtable = IReadOnlyListMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<Vector2>.IID,
					Vtable = IEnumerableMethods<Vector2>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods<object>.IID,
					Vtable = IEnumerableMethods<object>.AbiToProjectionVftablePtr
				},
				new ComWrappers.ComInterfaceEntry
				{
					IID = IEnumerableMethods.IID,
					Vtable = IEnumerableMethods.AbiToProjectionVftablePtr
				}
			};
		default:
			return null;
		}
	}

	private static string LookupRuntimeClassName(System.Type type)
	{
		switch (type.ToString())
		{
		case "NCWE.Formats.PopulationCharacter[]":
		case "System.Collections.Specialized.SingleItemReadOnlyList":
		case "NCWE.Core.AuthoredElement[]":
		case "System.Numerics.Vector3[]":
		case "NCWE.Studio.ElementResourceItem[]":
		case "System.Single[]":
		case "NCWE.Studio.Session.GcWatch.Pause[]":
		case "NCWE.Studio.MainWindow.PuppetChoice[]":
		case "System.String[]":
		case "NCWE.Studio.Session.StudioSession.OutlinerItem[]":
		case "NCWE.Studio.MainWindow.PopulationLibraryRow[]":
		case "NCWE.Core.Animation.AnimKey[]":
		case "<anonymous type: System.Int32 generation, System.String kind, System.String reason, System.Int32 count>[]":
		case "NCWE.Core.ScenePlacement[]":
		case "NCWE.Core.PlacementTransform[]":
		case "System.Int32[]":
		case "NCWE.Studio.Session.StudioSession.ZoneView[]":
		case "NCWE.Studio.MainWindow.CrowdProfileRow[]":
		case "System.Collections.Specialized.ReadOnlyList":
		case "<anonymous type: System.String type, System.String kind, System.Double mb, System.Int64 ticks>[]":
		case "NCWE.Core.Animation.AnimAsset[]":
		case "NCWE.Formats.Puppets.NifAnimationOption[]":
		case "NCWE.Studio.MainWindow.PopulationRow[]":
		case "NCWE.Studio.MainWindow.NifPropChoice[]":
		case "NCWE.Core.Navigation.NavZone[]":
		case "System.Numerics.Vector2[]":
			return "Microsoft.UI.Xaml.Interop.IBindableVector";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IList`1[System.Numerics.Vector2]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IVector`1<Windows.Foundation.Numerics.Vector2>>";
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.PlacementEdit]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.TrafficLaneState]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.ElevatorDefinition]":
		case "System.Collections.Generic.Dictionary`2[System.String,NCWE.Core.PlacementTransform]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.Terrain.TerrainCellData]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.CrowdProfile]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.Text.Json.Nodes.JsonNode]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,<anonymous type: System.Double avg, System.Double max, System.Int32 n>]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.UInt64,NCWE.Core.MeshAsset]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.UInt64,NCWE.Core.MeshAsset]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,<anonymous type: System.Double avg, System.Double max, System.Int32 n>]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.TrafficLaneState]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.Terrain.TerrainCellData]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.AuthoredElement]":
		case "System.Text.Json.Nodes.JsonObject":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.PlacementEdit]":
		case "System.Collections.Generic.Dictionary`2[System.UInt64,(NCWE.Core.Bounds3 GameBounds, System.Byte Level)`2[NCWE.Core.Bounds3,System.Byte]]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.RoadDefinition]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.UInt64,(NCWE.Core.Bounds3 GameBounds, System.Byte Level)`2[NCWE.Core.Bounds3,System.Byte]]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.AuthoredPlacement]":
		case "System.Collections.Generic.Dictionary`2[System.String,<anonymous type: System.Double avg, System.Double max, System.Int32 n>]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.Int32,(System.Int32, System.String)`2[System.Int32,System.String]]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.UInt64,(NCWE.Core.Bounds3 GameBounds, System.Byte Level)`2[NCWE.Core.Bounds3,System.Byte]]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.AuthoredPlacement]":
		case "System.Collections.Generic.Dictionary`2[System.String,System.String[]]":
		case "System.Collections.Generic.Dictionary`2[System.String,NCWE.Core.TrafficLaneState]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.RoadDefinition]":
		case "System.Collections.Generic.Dictionary`2[System.UInt64,NCWE.Core.MeshAsset]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.PlacementEdit]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.AuthoredElement]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.ProjectMaterial]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.ProjectMaterial]":
		case "System.Text.Json.Nodes.JsonArray":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.ElevatorDefinition]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.String[]]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,System.Text.Json.Nodes.JsonNode]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.PlacementTransform]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.Terrain.TerrainCellData]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.AuthoredElement]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.ProjectMaterial]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.ElevatorDefinition]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.CrowdProfile]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.AuthoredPlacement]":
		case "System.Collections.Generic.Dictionary`2[System.Int32,(System.Int32, System.String)`2[System.Int32,System.String]]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,NCWE.Core.RoadDefinition]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,System.String[]]":
		case "System.Collections.Immutable.ImmutableDictionary`2[System.String,NCWE.Core.CrowdProfile]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,NCWE.Core.PlacementTransform]":
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.Int32,(System.Int32, System.String)`2[System.Int32,System.String]]":
			return "Windows.Foundation.Collections.IIterable`1<Object>";
		case "System.Collections.Generic.List`1[(System.String, System.Collections.Generic.List)`2[System.String,System.Collections.Generic.List`1[NCWE.Studio.MainWindow+MaterialChoice]]]":
		case "System.Collections.Generic.List`1[NCWE.Core.RoadDefinition]":
		case "System.Collections.Generic.List`1[(NCWE.Core.Navigation.NavTileKey, NCWE.Core.Navigation.NavTile, NCWE.Core.Navigation.NavTile, System.Boolean)`4[NCWE.Core.Navigation.NavTileKey,NCWE.Core.Navigation.NavTile,NCWE.Core.Navigation.NavTile,System.Boolean]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.AuthoredElement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Session.PrefabLibrary+Entry]":
		case "System.Collections.Generic.List`1[NCWE.Core.MeshEditing.UvSeam]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Session.StudioSession+MarkerIcon]":
		case "System.Collections.Generic.List`1[NCWE.Core.Animation.AnimAsset]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.RoadDefinition]":
		case "System.Collections.Generic.List`1[NCWE.Studio.BookmarkItem]":
		case "System.Collections.Generic.List`1[(System.String, System.String)`2[System.String,System.String]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Session.StudioSession+ElevatorLabel]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Credits.CreditsCatalog+Component]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Audio.StudioAudio+GameSource]":
		case "System.Collections.Generic.List`1[NCWE.Core.AuthoredElement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.LibraryEffectItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.PrefabCard]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Credits.CreditsCatalog+Component]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(System.String, System.Collections.Generic.List)`2[System.String,System.Collections.Generic.List`1[NCWE.Studio.MainWindow+MaterialChoice]]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.ElementResourceItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.ScenePlacement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.AuthoredPlacement]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Viewport.NoteMark]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Audio.StudioAudio+GameSource]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Session.StudioSession+OutlinerItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Session.StudioSession+ElevatorLabel]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.DecalCard]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.MainWindow+MaterialChoice]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Session.PrefabLibrary+Entry]":
		case "System.Collections.Generic.List`1[(System.String k, System.Single)`2[System.String,System.Single]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(NCWE.Core.Animation.RigAnimation Animation, System.Single Time, System.Single Weight)`3[NCWE.Core.Animation.RigAnimation,System.Single,System.Single]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.DecalCard]":
		case "System.Collections.Generic.List`1[NCWE.Studio.LibraryEffectItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.MeshEditing.UvSeam]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Viewport.CollabPeer]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.AuthoredCollision]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(System.String, System.String)`2[System.String,System.String]]":
		case "System.Collections.Generic.List`1[(NCWE.Core.Animation.RigAnimation Animation, System.Single Time, System.Single Weight)`3[NCWE.Core.Animation.RigAnimation,System.Single,System.Single]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.MainWindow+ElevatorLook]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.MainWindow+ElevatorLook]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Text.Json.Nodes.JsonNode]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.ElementResourceItem]":
		case "System.Collections.Generic.List`1[NCWE.Core.AuthoredPlacement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Collections.Generic.KeyValuePair`2[System.String,System.Text.Json.Nodes.JsonNode]]":
		case "System.Collections.Generic.List`1[NCWE.Core.ScenePlacement]":
		case "System.Collections.Generic.List`1[NCWE.Studio.PrefabCard]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Audio.StudioAudio+Source]":
		case "System.Collections.Generic.List`1[NCWE.Studio.Viewport.CollabPeer]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.EntityItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.ElevatorFloor]":
		case "System.Collections.Generic.List`1[NCWE.Studio.EntityItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.McpDiagnostics+Check]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.SourcePlacement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Core.Animation.AnimAsset]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(NCWE.Core.Navigation.NavTileKey, NCWE.Core.Navigation.NavTile, NCWE.Core.Navigation.NavTile, System.Boolean)`4[NCWE.Core.Navigation.NavTileKey,NCWE.Core.Navigation.NavTile,NCWE.Core.Navigation.NavTile,System.Boolean]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Session.StudioSession+MarkerIcon]":
		case "System.Collections.Generic.List`1[NCWE.Core.AuthoredCollision]":
		case "System.Collections.Generic.List`1[NCWE.Core.ElevatorFloor]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Viewport.NoteMark]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(System.String k, System.Single)`2[System.String,System.Single]]":
		case "System.Collections.Generic.List`1[NCWE.Studio.MainWindow+MaterialChoice]":
		case "System.Collections.Generic.List`1[(System.String Lane, System.Single EntryPosition)`2[System.String,System.Single]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Session.StudioSession+OutlinerItem]":
		case "System.Collections.Generic.List`1[NCWE.Core.SourcePlacement]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[(System.String Lane, System.Single EntryPosition)`2[System.String,System.Single]]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.BookmarkItem]":
		case "System.Collections.Generic.List`1[NCWE.Studio.McpDiagnostics+Check]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.Audio.StudioAudio+Source]":
			return "Windows.Foundation.Collections.IVectorView`1<Object>";
		case "System.Collections.Generic.HashSet`1[System.String]":
			return "Windows.Foundation.Collections.IIterable`1<String>";
		case "System.Collections.Generic.List`1[System.String]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.String]":
			return "Windows.Foundation.Collections.IVector`1<String>";
		case "System.Collections.Generic.List`1[NCWE.Studio.LibrarySoundItem]":
		case "System.Collections.Generic.List`1[NCWE.Studio.LibraryNavItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.LibrarySoundItem]":
		case "System.Collections.ObjectModel.ObservableCollection`1[NCWE.Studio.OutlinerRow]":
		case "System.Collections.Generic.List`1[NCWE.Studio.LibraryItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.OutlinerRow]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.LibraryItem]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[NCWE.Studio.LibraryNavItem]":
			return "Windows.Foundation.Collections.IVectorView`1<Microsoft.UI.Xaml.Data.INotifyPropertyChanged>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.KeyValuePair`2[System.String,System.UInt64]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IKeyValuePair`2<String, UInt64>>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.String]":
			return "Windows.Foundation.Collections.IIterator`1<String>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IEnumerable`1[System.Numerics.Vector2]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IIterable`1<Windows.Foundation.Numerics.Vector2>>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IEnumerable`1[System.Object]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IIterable`1<Object>>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.IList]":
			return "Windows.Foundation.Collections.IIterator`1<Microsoft.UI.Xaml.Interop.IBindableVector>";
		case "System.Collections.Generic.List`1[System.Numerics.Vector3]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Numerics.Vector3]":
			return "Windows.Foundation.Collections.IVector`1<Windows.Foundation.Numerics.Vector3>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.IEnumerable]":
			return "Windows.Foundation.Collections.IIterator`1<Microsoft.UI.Xaml.Interop.IBindableIterable>";
		case "System.Threading.Tasks.Task`1[Microsoft.UI.Xaml.Controls.ContentDialogResult]":
		case "NCWE.Formats.GameAudio.GameSounds":
		case "System.Threading.Tasks.Task`1[(System.Collections.Generic.List, System.Collections.Generic.List, NCWE.Studio.Session.StudioSession.TrafficLaneView[])`3[System.Collections.Generic.List`1[NCWE.Render.DebugLine],System.Collections.Generic.List`1[NCWE.Render.DebugTriangle],NCWE.Studio.Session.StudioSession.TrafficLaneView[]]]":
		case "NCWE.Formats.GameArchiveIndex":
		case "NAudio.Wave.WasapiOut":
		case "System.Threading.Tasks.Task`1[(System.Collections.Generic.List lines, System.Collections.Generic.List fills, System.Boolean)`3[System.Collections.Generic.List`1[NCWE.Render.DebugLine],System.Collections.Generic.List`1[NCWE.Render.DebugTriangle],System.Boolean]]":
			return "Windows.Foundation.IClosable";
		case "System.Collections.Generic.Dictionary`2[System.String,System.UInt64]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.UInt64]":
			return "Windows.Foundation.Collections.IMap`2<String, UInt64>";
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Numerics.Vector2[]]":
		case "System.Collections.Generic.List`1[System.Numerics.Vector2[]]":
			return "Windows.Foundation.Collections.IVectorView`1<Microsoft.UI.Xaml.Interop.IBindableVector>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.ComponentModel.INotifyPropertyChanged]":
			return "Windows.Foundation.Collections.IIterator`1<Microsoft.UI.Xaml.Data.INotifyPropertyChanged>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.KeyValuePair`2[System.String,System.String]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IKeyValuePair`2<String, String>>";
		case "System.Collections.Generic.KeyValuePair`2[System.String,System.String]":
			return "Windows.Foundation.Collections.IKeyValuePair`2<String, String>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Numerics.Vector2]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Numerics.Vector2>";
		case "System.Collections.Generic.Dictionary`2[System.String,System.String]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.String]":
			return "Windows.Foundation.Collections.IMap`2<String, String>";
		case "System.Collections.Generic.List`1[System.Int32]":
		case "System.Collections.ObjectModel.ReadOnlyCollection`1[System.Int32]":
			return "Windows.Foundation.Collections.IVector`1<Int32>";
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,System.UInt64]":
			return "Windows.Foundation.Collections.IMapView`2<String, UInt64>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Object]":
			return "Windows.Foundation.Collections.IIterator`1<Object>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Int32]":
			return "Windows.Foundation.Collections.IIterator`1<Int32>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IEnumerable`1[System.Char]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IIterable`1<Char>>";
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.UInt64,System.String]":
			return "Windows.Foundation.Collections.IMapView`2<UInt64, String>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Single]":
			return "Windows.Foundation.Collections.IIterator`1<Single>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.KeyValuePair`2[System.UInt64,System.String]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IKeyValuePair`2<UInt64, String>>";
		case "ABI.System.Collections.Generic.ConstantSplittableMap`2[System.String,System.String]":
			return "Windows.Foundation.Collections.IMapView`2<String, String>";
		case "System.Collections.Generic.KeyValuePair`2[System.String,System.UInt64]":
			return "Windows.Foundation.Collections.IKeyValuePair`2<String, UInt64>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IReadOnlyList`1[System.Object]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IVectorView`1<Object>>";
		case "System.Collections.Generic.Dictionary`2[System.UInt64,System.String]":
		case "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.UInt64,System.String]":
			return "Windows.Foundation.Collections.IMap`2<UInt64, String>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Collections.Generic.IReadOnlyList`1[System.Numerics.Vector2]]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Collections.IVectorView`1<Windows.Foundation.Numerics.Vector2>>";
		case "ABI.System.Collections.Generic.ToAbiEnumeratorAdapter`1[System.Numerics.Vector3]":
			return "Windows.Foundation.Collections.IIterator`1<Windows.Foundation.Numerics.Vector3>";
		case "System.Collections.Generic.HashSet`1[System.Int32]":
			return "Windows.Foundation.Collections.IIterable`1<Int32>";
		case "System.Collections.Generic.KeyValuePair`2[System.UInt64,System.String]":
			return "Windows.Foundation.Collections.IKeyValuePair`2<UInt64, String>";
		default:
			return null;
		}
	}
}
