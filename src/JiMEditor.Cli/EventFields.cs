using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JiME;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

/// <summary>
/// The fields of the supported event types. Names and types come from the model classes by reflection;
/// only the meanings are written here, and a test fails when a field has none.
/// </summary>
public static class EventFields
{
	/// <summary>Set by the tool, not by the author.</summary>
	public static readonly string[] Managed = ["GUID", "interactionType", "isEmpty", "hasActivated"];

	public static readonly Dictionary<string, Type> Types = new( StringComparer.OrdinalIgnoreCase )
	{
		["Text"] = typeof( TextInteraction ),
		["StatTest"] = typeof( TestInteraction ),
	};

	public static readonly Dictionary<string, string> Descriptions = new()
	{
		["dataName"] = "Unique event name. A suffix such as GRP1 puts a token event in random group GRP1.",
		["triggerName"] = "Trigger that starts this event. Leave None for token events.",
		["triggerAfterName"] = "Trigger fired when the event resolves, whatever the outcome.",
		["isTokenInteraction"] = "true: players start it from a token on a tile.",
		["tokenType"] = "Token shown on the board (token events only).",
		["personType"] = "Figure used when tokenType is Person.",
		["terrainType"] = "Piece used when tokenType is Terrain.",
		["tokenInteractionText"] = "Custom label for the token's action button.",
		["textBookData"] = "Flavor text, shown when a player inspects the token and before spending the action.",
		["eventBookData"] = "Event text, shown when the event activates.",
		["loreReward"] = "Lore given when the event activates.",
		["xpReward"] = "XP given when the event activates.",
		["threatReward"] = "Threat removed when the event activates.",
		["isReusable"] = "true: a random group may place this event again in a later tile block.",
		["isPersistent"] = "Text events: the token stays on the board after use.",
		["persistentText"] = "Text shown on later visits to a persistent token.",
		["testAttribute"] = "Stat the hero tests.",
		["altTestAttribute"] = "Second stat the player may use instead (needs noAlternate false).",
		["noAlternate"] = "true: only testAttribute may be used.",
		["successValue"] = "Successes needed.",
		["isCumulative"] = "true: the token stays until the test succeeds. See passFail.",
		["passFail"] = "With isCumulative: true = retry until one attempt passes; false = successes add up across attempts.",
		["successTrigger"] = "Trigger fired on success.",
		["failTrigger"] = "Trigger fired on failure (not used by cumulative tests).",
		["passBookData"] = "Text shown on success.",
		["failBookData"] = "Text shown on failure (not used by cumulative tests).",
		["progressBookData"] = "Text shown after an unsuccessful attempt at a cumulative test.",
		["rewardLore"] = "Extra lore on success.",
		["rewardXP"] = "Extra XP on success.",
		["rewardThreat"] = "Threat removed on success.",
		["failThreat"] = "Threat added on failure.",

		["hasActivated"] = "Persistent tokens only. true: clicking the token skips the button, flavor and event text and shows persistentText.",

		// Tile blocks
		["flavorBookData"] = "Text shown when the block appears.",
		["triggeredBy"] = "Trigger that makes the block appear. Every block but Start needs one.",
		["exploreTrigger"] = "Trigger fired when the first tile of the block is explored.",
		["exploredAllTilesTrigger"] = "Trigger fired when every tile of the block is explored.",
		["isRandomTiles"] = "true: the app arranges the tiles randomly. Start should be false.",
		["isDynamic"] = "true: the block may never appear (optional area).",
		["randomInteractionGroup"] = "Group such as GRP1 whose events are dealt onto this block, or None.",
		["randomInteractionGroupCount"] = "How many events of the group to place.",

		// Objectives
		["objectiveReminder"] = "Short goal shown on screen all the time.",
		["skipSummary"] = "true: no popup when the objective starts.",
		["triggeredByName"] = "Trigger that starts the objective (None for the first one).",
		["nextTrigger"] = "Trigger fired when the objective is completed.",

		// Scenario
		["scenarioName"] = "Title of the scenario.",
		["introBookData"] = "Introduction shown at the start.",
		["specialInstructions"] = "Setup notes shown before the scenario loads.",
		["objectiveName"] = "Name of the first objective, or None.",
		["threatMax"] = "Size of the threat track.",
		["threatNotUsed"] = "true: no threat clock.",
		["shadowFear"] = "Fear dealt in the shadow phase.",
		["collections"] = "Collections used, comma separated. Core Set is always included.",

		// Resolutions
		["pages"] = "The ending text.",
	};

	/// <summary>What can be read and set on the other kinds of thing.</summary>
	public static readonly Dictionary<string, (Type Type, string[] Fields)> Kinds = new( StringComparer.OrdinalIgnoreCase )
	{
		["block"] = (typeof( Chapter ), ["dataName", "flavorBookData", "triggeredBy", "exploreTrigger", "exploredAllTilesTrigger",
			"isRandomTiles", "isDynamic", "randomInteractionGroup", "randomInteractionGroupCount"]),
		["objective"] = (typeof( Objective ), ["dataName", "objectiveReminder", "textBookData", "skipSummary", "triggeredByName",
			"triggerName", "nextTrigger", "loreReward", "xpReward", "threatReward"]),
		["scenario"] = (typeof( Scenario ), ["scenarioName", "introBookData", "specialInstructions", "objectiveName", "threatMax",
			"threatNotUsed", "shadowFear", "loreReward", "xpReward"]),
		["resolution"] = (typeof( TextBookData ), ["pages", "triggerName"]),
	};

	/// <summary>Descriptions that differ from the event meaning of the same field name.</summary>
	public static string Describe( string kind, string field ) => (kind, field) switch
	{
		("block", "dataName") => "Unique tile block name.",
		("objective", "dataName") => "Unique objective name.",
		("objective", "textBookData") => "Summary popup shown when the objective starts.",
		("objective", "triggerName") => "Trigger that completes the objective.",
		("objective" or "scenario", "loreReward" or "xpReward" or "threatReward") => "Reward on completion.",
		("resolution", "triggerName") => "Trigger that shows this ending.",
		_ => Descriptions.GetValueOrDefault( field, "" ),
	};

	public static PropertyInfo[] Of( string kind )
	{
		var (type, fields) = Kinds[kind];
		return fields.Select( f => type.GetProperty( f )! ).ToArray();
	}

	public static readonly string[] TriggerFields = ["triggerName", "triggerAfterName", "successTrigger", "failTrigger",
		"triggeredBy", "exploreTrigger", "exploredAllTilesTrigger", "triggeredByName", "nextTrigger"];

	public static IEnumerable<PropertyInfo> Of( Type type ) =>
		type.GetProperties( BindingFlags.Public | BindingFlags.Instance )
			.Where( p => p.CanRead && p.CanWrite
				// hasActivated is normally runtime state, but on Text events the editor offers it as an option
				&& (!Managed.Contains( p.Name ) || p.Name == "hasActivated" && type == typeof( TextInteraction ))
				&& p.GetCustomAttribute<Newtonsoft.Json.JsonIgnoreAttribute>() == null
				&& !p.Name.StartsWith( "translation" ) )
			.OrderBy( p => p.Name != "dataName" ).ThenBy( p => p.Name );

	public static string TypeName( Type type ) =>
		type == typeof( TextBookData ) ? "text"
		: type == typeof( bool ) ? "true/false"
		: type == typeof( int ) ? "number"
		: type.IsEnum ? "one of: " + string.Join( ", ", Enum.GetNames( type ) )
		: "string";

	public static JToken Read( object target, PropertyInfo property )
	{
		var value = property.GetValue( target );
		return value switch
		{
			null => JValue.CreateNull(),
			TextBookData book => book.pages.Count == 1 ? book.pages[0] : new JArray( book.pages ),
			List<string> pages => pages.Count == 1 ? pages[0] : new JArray( pages ),
			Enum e => e.ToString(),
			_ => JToken.FromObject( value ),
		};
	}

	public static void Write( object target, PropertyInfo property, JToken value )
	{
		var type = property.PropertyType;
		CliException Bad() => new( $"{property.Name} must be {TypeName( type )}, not {value.ToString( Newtonsoft.Json.Formatting.None )}" );

		if ( type == typeof( List<string> ) )
		{
			if ( value.Type != JTokenType.String )
				throw new CliException( $"{property.Name} must be a string" );
			property.SetValue( target, new List<string> { value.Value<string>()! } );
		}
		else if ( type == typeof( TextBookData ) )
		{
			// Accept a plain string, or the .jime shape {"pages":["..."]}.
			var page = value is JObject o ? (o["pages"] as JArray)?.FirstOrDefault() : value;
			if ( page?.Type != JTokenType.String )
				throw Bad();
			var book = (TextBookData)property.GetValue( target )!;
			book.pages = [page.Value<string>()!];
		}
		else if ( type.IsEnum )
		{
			// Names only: a bare number would silently accept values the game does not have.
			var name = Enum.GetNames( type ).FirstOrDefault( n => n.Equals( value.ToString(), StringComparison.OrdinalIgnoreCase ) );
			property.SetValue( target, Enum.Parse( type, name ?? throw Bad() ) );
		}
		else if ( type == typeof( bool ) )
		{
			if ( !bool.TryParse( value.ToString(), out var b ) )
				throw Bad();
			property.SetValue( target, b );
		}
		else if ( type == typeof( int ) )
		{
			if ( !int.TryParse( value.ToString(), out var i ) || i < 0 )
				throw Bad();
			property.SetValue( target, i );
		}
		else if ( type == typeof( string ) )
		{
			if ( value.Type != JTokenType.String )
				throw Bad();
			property.SetValue( target, value.Value<string>() );
		}
		else
			throw new CliException( $"{property.Name} cannot be set by this tool yet" );
	}
}
