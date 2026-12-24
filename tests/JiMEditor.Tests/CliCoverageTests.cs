using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using JiME;
using JiMEditor.Cli;
using Xunit;

namespace JiMEditor.Avalonia.Tests;

/// <summary>
/// Fails when the editor gains an event type or a saved property that the command-line tool neither
/// offers nor lists here as deliberately left out. Add it to the tool, or add it here with a reason.
/// </summary>
public class CliCoverageTests
{
	static readonly Dictionary<InteractionType, string> UnsupportedEvents = new()
	{
		[InteractionType.Darkness] = "no longer offered by the editor",
		[InteractionType.Start] = "added automatically",
	};

	static readonly Dictionary<Type, string[]> UnsupportedProperties = new()
	{
		[typeof( Chapter )] = ["GUID", "isEmpty", "triggerName", "triggerObserver", "tileObserver", "noFlavorText",
			"isStart", "isPreExplored", "usesRandomGroups", "attachHint", "attachTileHint", "tileDensityPreference",
			"randomTilePool"],
		[typeof( Objective )] = ["GUID", "isEmpty", "eventName", "triggerName"],
	};

	[Fact]
	public void EveryEventType_IsSupportedOrDeliberatelyLeftOut()
	{
		foreach ( var type in Enum.GetValues<InteractionType>() )
			Assert.True( EventFields.Types.ContainsKey( type.ToString() ) != UnsupportedEvents.ContainsKey( type ),
				$"Event type {type}: add it to the command-line tool, or list it as left out" );
	}

	[Fact]
	public void EveryEventProperty_IsReachable() => ModelTestEnvironment.RunInSta( () =>
	{
		ModelTestEnvironment.EnsureUtilsInitialized();
		foreach ( var (name, type) in EventFields.Types )
		{
			var fields = EventFields.Of( type ).Select( p => p.Name ).ToHashSet();
			var unreachable = type.GetProperties( BindingFlags.Public | BindingFlags.Instance )
				.Where( p => p.CanWrite && p.GetSetMethod() != null
					&& p.GetCustomAttribute<Newtonsoft.Json.JsonIgnoreAttribute>() == null
					&& !p.Name.StartsWith( "translation" ) )
				.Select( p => p.Name ).Distinct()
				.Where( p => !fields.Contains( p ) && !EventFields.Managed.Contains( p ) && !EventFields.Replaced.Contains( p )
					&& !(name == "Persistent" && p == "isTokenInteraction") )
				.ToList();
			Assert.True( unreachable.Count == 0, $"{name} events: no way to set {string.Join( ", ", unreachable )}" );
		}
	} );

	[Fact]
	public void EveryEventField_HasADescription()
	{
		foreach ( var type in EventFields.Types.Values )
			foreach ( var field in EventFields.Of( type ).Select( p => p.Name ) )
				Assert.True( EventFields.Descriptions.ContainsKey( field ), $"No description for {field}" );
	}

	[Fact]
	public void EveryEnemyBonusAndAttackProperty_IsReachable()
	{
		AssertReachable( typeof( MonsterModifier ), CustomEnemies.ModifierFields, ["id", "isEmpty", "GUID", "triggerName", "group"] );
		AssertReachable( typeof( MonsterActivationItem ), CustomEnemies.AttackFields, ["id", "dataName", "isEmpty", "GUID", "triggerName", "valid"] );
	}

	static void AssertReachable( Type type, string[] fields, string[] leftOut )
	{
		var unreachable = type.GetProperties( BindingFlags.Public | BindingFlags.Instance )
			.Where( p => p.GetSetMethod() != null && !p.Name.StartsWith( "translation" ) )
			.Select( p => p.Name ).Distinct().Except( fields ).Except( leftOut ).ToList();
		Assert.True( unreachable.Count == 0, $"{type.Name}: no way to set {string.Join( ", ", unreachable )}" );
	}

	[Theory]
	[InlineData( "block" )]
	[InlineData( "objective" )]
	public void EveryItemProperty_IsReachableOrDeliberatelyLeftOut( string kind )
	{
		var type = EventFields.Kinds[kind].Type;
		var fields = EventFields.Kinds[kind].Fields;
		var unreachable = type.GetProperties( BindingFlags.Public | BindingFlags.Instance )
			.Where( p => p.GetSetMethod() != null && !p.Name.StartsWith( "translation" ) )
			.Select( p => p.Name ).Distinct()
			.Where( p => !fields.Contains( p ) && !UnsupportedProperties[type].Contains( p ) )
			.ToList();
		Assert.True( unreachable.Count == 0, $"{kind}: no way to set {string.Join( ", ", unreachable )}" );
	}
}
