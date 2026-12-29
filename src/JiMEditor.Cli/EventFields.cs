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
	public static readonly string[] Managed = ["GUID", "interactionType", "isEmpty", "hasActivated", "replaceWithGUID"];

	public static readonly Dictionary<string, Type> Types = new( StringComparer.OrdinalIgnoreCase )
	{
		["Text"] = typeof( TextInteraction ),
		["StatTest"] = typeof( TestInteraction ),
		["Threat"] = typeof( ThreatInteraction ),
		["Decision"] = typeof( DecisionInteraction ),
		["Dialog"] = typeof( DialogInteraction ),
		["Branch"] = typeof( BranchInteraction ),
		["MultiEvent"] = typeof( MultiEventInteraction ),
		["Conditional"] = typeof( ConditionalInteraction ),
		["Persistent"] = typeof( PersistentTokenInteraction ),
		["Replace"] = typeof( ReplaceTokenInteraction ),
		["Reward"] = typeof( RewardInteraction ),
		["Item"] = typeof( ItemInteraction ),
		["Title"] = typeof( TitleInteraction ),
		["Corruption"] = typeof( CorruptionInteraction ),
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
		["isAlwaysAdded"] = "true: a random group places this event in every game, in a random space.",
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

		// Threat events
		["basePoolPoints"] = "Points spent on a random enemy pool. 0 with only scripted groups.",
		["difficultyBias"] = "Which enemies the random pool favours.",
		["enemies"] = "Enemy types the random pool may use. See: yj catalog monsters",
		["groups"] = "Scripted enemy groups, a list such as [{\"enemy\":\"OrcHunter\",\"count\":2}].",
		["triggerDefeatedName"] = "Trigger fired when all the enemies are defeated.",

		// Decision and dialog
		["choice1"] = "First choice.",
		["choice2"] = "Second choice.",
		["choice3"] = "Third choice.",
		["isThreeChoices"] = "true: offer the third choice.",
		["choice1Trigger"] = "Trigger fired by the first choice.",
		["choice2Trigger"] = "Trigger fired by the second choice.",
		["choice3Trigger"] = "Trigger fired by the third choice.",
		["c1Text"] = "Reply shown for the first choice.",
		["c2Text"] = "Reply shown for the second choice.",
		["c3Text"] = "Reply shown for the third choice.",
		["c1Trigger"] = "Trigger fired by the first choice.",
		["c2Trigger"] = "Trigger fired by the second choice.",
		["c3Trigger"] = "Trigger fired by the third choice.",

		// Branch, multi-event, conditional
		["branchTestEvent"] = "true: run an event depending on the result; false: fire a trigger.",
		["triggerTest"] = "Trigger whose state is checked.",
		["triggerIsSet"] = "Event run if triggerTest has fired.",
		["triggerNotSet"] = "Event run if triggerTest has not fired.",
		["triggerIsSetTrigger"] = "Trigger fired if triggerTest has fired.",
		["triggerNotSetTrigger"] = "Trigger fired if triggerTest has not fired.",
		["eventList"] = "Events to run (list or comma separated).",
		["triggerList"] = "Triggers (list or comma separated): to fire for MultiEvent, to watch for Conditional.",
		["usingTriggers"] = "true: fire triggerList; false: run eventList.",
		["isSilent"] = "true: show no text of its own.",
		["finishedTrigger"] = "Trigger fired once the condition is met.",
		["triggersRequiredCount"] = "How many of triggerList must fire. 0 means all.",

		// Persistent and replace
		["eventToActivate"] = "Token event run each time the token is used.",
		["alternativeTextTrigger"] = "Once this trigger has fired, show alternativeBookData instead.",
		["alternativeBookData"] = "Text shown after alternativeTextTrigger.",
		["eventToReplace"] = "Token event whose token is swapped out.",
		["replaceWithEvent"] = "Token event whose token takes its place.",
		["noText"] = "true: swap silently.",

		// Rewards
		["rewardLore"] = "Lore given when the event resolves.",
		["rewardXP"] = "XP given when the event resolves.",
		["items"] = "Items given, by id or name. See: yj catalog items",
		["titles"] = "Titles given, by id or name. See: yj catalog titles",
		["randomizedItemsCount"] = "How many to give, picked at random from items. 0 counts as 1.",
		["randomizedTitlesCount"] = "How many to give, picked at random from titles. 0 counts as 1.",
		["fallbackTrigger"] = "Trigger fired if the reward cannot be given.",
		["loreFallback"] = "Lore given instead.",
		["xpFallback"] = "XP given instead.",
		["threatFallback"] = "Threat added instead.",
		["instructionText"] = "Instructions shown with the corruption.",
		["corruption"] = "Amount of corruption.",
		["corruptionTarget"] = "Who receives it.",

		// Scenario settings
		["scenarioVersion"] = "Your version number for the scenario.",
		["projectType"] = "Standalone or Campaign.",
		["loreStartValue"] = "Lore at the start.",
		["xpStartValue"] = "XP at the start.",
		["ignoreTokenLimits"] = "true: allow more tokens than a tile has spaces.",
		["useTileGraphics"] = "true: the editor draws tile artwork.",
		["initialScout"] = "Cards scouted at the start.",
		["subsequentScout"] = "Cards scouted later.",
		["lastStandFailedResolution"] = "Name of the ending used when a last stand fails.",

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
			"isRandomTiles", "isDynamic", "isPreExplored", "randomInteractionGroup", "randomInteractionGroupCount"]),
		["objective"] = (typeof( Objective ), ["dataName", "objectiveReminder", "textBookData", "skipSummary", "triggeredByName",
			"triggerName", "nextTrigger", "loreReward", "xpReward", "threatReward"]),
		["scenario"] = (typeof( Scenario ), ["scenarioName", "introBookData", "specialInstructions", "objectiveName", "threatMax",
			"threatNotUsed", "shadowFear", "loreReward", "xpReward",
			"scenarioVersion", "projectType", "loreStartValue", "xpStartValue", "ignoreTokenLimits", "useTileGraphics",
			"initialScout", "subsequentScout", "lastStandFailedResolution"]),
		["resolution"] = (typeof( TextBookData ), ["pages", "triggerName"]),
	};

	/// <summary>Descriptions that differ from the event meaning of the same field name.</summary>
	public static string Describe( string kind, string field ) => (kind, field) switch
	{
		("block", "dataName") => "Unique tile block name.",
		("block", "isPreExplored") => "Start block only: its tiles begin explored, with no exploration token (the default).",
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
		"triggeredBy", "exploreTrigger", "exploredAllTilesTrigger", "triggeredByName", "nextTrigger",
		"triggerDefeatedName", "choice1Trigger", "choice2Trigger", "choice3Trigger", "c1Trigger", "c2Trigger", "c3Trigger",
		"triggerTest", "triggerIsSetTrigger", "triggerNotSetTrigger", "finishedTrigger", "triggerList",
		"alternativeTextTrigger", "fallbackTrigger"];

	/// <summary>Fields that name another event.</summary>
	public static readonly string[] EventNameFields = ["triggerIsSet", "triggerNotSet", "eventList",
		"eventToActivate", "eventToReplace", "replaceWithEvent"];

	/// <summary>Saved properties offered under a friendlier name, see <see cref="ListFields"/>.</summary>
	public static readonly string[] Replaced = ["includedEnemies", "monsterCollection", "itemList", "titleList"];

	public static IEnumerable<PropertyInfo> Of( Type type ) =>
		type.GetProperties( BindingFlags.Public | BindingFlags.Instance )
			.Where( p => p.CanRead && p.CanWrite
				// hasActivated is normally runtime state, but on Text events the editor offers it as an option
				&& (!Managed.Contains( p.Name ) || p.Name == "hasActivated" && type == typeof( TextInteraction ))
				&& !Replaced.Contains( p.Name )
				&& !(p.Name == "isTokenInteraction" && type == typeof( PersistentTokenInteraction ))
				&& p.GetCustomAttribute<Newtonsoft.Json.JsonIgnoreAttribute>() == null
				&& !p.Name.StartsWith( "translation" ) )
			// Overridden or re-declared properties show up twice; keep the most derived one.
			.GroupBy( p => p.Name ).Select( g => g.First() )
			.OrderBy( p => p.Name != "dataName" ).ThenBy( p => p.Name );

	public static string TypeName( Type type ) =>
		type == typeof( TextBookData ) ? "text"
		: type == typeof( bool ) ? "true/false"
		: type == typeof( int ) ? "number"
		: type == typeof( System.Collections.ObjectModel.ObservableCollection<string> ) ? "list of names"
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
			System.Collections.ObjectModel.ObservableCollection<string> names => new JArray( names ),
			_ => JToken.FromObject( value ),
		};
	}

	public static void Write( object target, PropertyInfo property, JToken value )
	{
		var type = property.PropertyType;
		CliException Bad() => new( $"{property.Name} must be {TypeName( type )}, not {value.ToString( Newtonsoft.Json.Formatting.None )}" );

		if ( type == typeof( System.Collections.ObjectModel.ObservableCollection<string> ) )
		{
			var names = Names( property.Name, value );
			var list = (System.Collections.ObjectModel.ObservableCollection<string>)property.GetValue( target )!;
			list.Clear();
			foreach ( var name in names )
				list.Add( name );
		}
		else if ( type == typeof( List<string> ) )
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

	/// <summary>A list of names, given as a JSON array or as "a,b,c".</summary>
	public static List<string> Names( string field, JToken value )
	{
		if ( value.Type == JTokenType.String )
		{
			var text = value.Value<string>()!.Trim();
			if ( !text.StartsWith( '[' ) )
				return text.Split( ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ).ToList();
			try { value = JArray.Parse( text ); }
			catch ( Newtonsoft.Json.JsonException ) { throw new CliException( $"{field} is not a valid list" ); }
		}
		if ( value is not JArray array )
			throw new CliException( $"{field} must be a list" );
		return array.Select( v => v.ToString() ).ToList();
	}
}
