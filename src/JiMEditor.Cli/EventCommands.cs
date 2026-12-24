using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JiME;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

static class EventCommands
{
	public static bool Run( string command, string[] op, Scenario s, TextReader input, TextWriter output )
	{
		string Arg( int i, string what ) => i < op.Length ? op[i] : throw new CliException( $"Missing {what}. Run yj help." );

		switch ( command )
		{
			case "get":
				output.WriteLine( Describe( s, Find( s, Arg( 2, "event name" ) ) ).ToString() );
				return false;

			case "add":
				var added = Add( s, Commands.ReadJson( op, input ) );
				output.WriteLine( $"Added {added.interactionType} event \"{added.dataName}\"" );
				return true;

			case "set":
				var target = Editable( Find( s, Arg( 2, "event name" ) ) );
				var changes = Commands.Pairs( op.Skip( 3 ) );
				if ( changes.ContainsKey( "dataName" ) )
					throw new CliException( "Use yj rename to change a name" );
				Commands.Tracked( s, target, () => Apply( s, target, changes ) );
				UpdateTokens( s, target );
				output.WriteLine( $"Updated \"{target.dataName}\"" );
				return true;

			case "rename":
				var item = Editable( Find( s, Arg( 2, "old name" ) ) );
				var newName = Arg( 3, "new name" );
				RequireNewName( s, newName );
				var oldName = item.dataName;
				Commands.Tracked( s, item, () => item.dataName = newName );
				References.Replace( s, RefKind.Event, oldName, newName );
				output.WriteLine( $"Renamed \"{oldName}\" to \"{newName}\"" );
				return true;

			case "remove":
				var doomed = Find( s, Arg( 2, "event name" ) );
				if ( doomed is StartInteraction )
					throw new CliException( "The Starting Position cannot be removed" );
				var users = References.To( s, RefKind.Event, doomed.dataName ).Where( o => o != $"event \"{doomed.dataName}\"" ).ToList();
				if ( users.Count > 0 && !op.Contains( "--force" ) )
					throw new CliException( $"\"{doomed.dataName}\" is used by {string.Join( ", ", users )}. Add --force to remove it and those links" );
				References.Replace( s, RefKind.Event, doomed.dataName, null );
				s.interactionObserver.Remove( doomed );
				output.WriteLine( $"Removed event \"{doomed.dataName}\"" );
				return true;

			default:
				throw new CliException( $"Cannot {command} an event" );
		}
	}

	static IInteraction Find( Scenario s, string name ) =>
		s.interactionObserver.FirstOrDefault( i => i.dataName == name && name != "None" )
		?? throw new CliException( $"No event named \"{name}\". Run: yj list <file> events" );

	static InteractionBase Editable( IInteraction interaction ) =>
		EventFields.Types.Values.Contains( interaction.GetType() )
			? (InteractionBase)interaction
			: throw new CliException( $"{interaction.interactionType} events cannot be changed" );

	static void RequireNewName( Scenario s, string? name )
	{
		if ( string.IsNullOrWhiteSpace( name ) || name == "None" )
			throw new CliException( "A name is required, and cannot be None" );
		if ( s.interactionObserver.Any( i => i.dataName == name ) )
			throw new CliException( $"An event named \"{name}\" already exists" );
	}

	static InteractionBase Add( Scenario s, JObject fields )
	{
		var typeName = (string?)fields["interactionType"];
		if ( typeName == null || !EventFields.Types.TryGetValue( typeName, out var type ) )
			throw new CliException( "interactionType must be one of: " + string.Join( ", ", EventFields.Types.Keys ) );
		var name = (string?)fields["dataName"];
		RequireNewName( s, name );

		var interaction = (InteractionBase)Activator.CreateInstance( type, name )!;
		var rest = (JObject)fields.DeepClone();
		rest.Remove( "interactionType" );
		rest.Remove( "dataName" );
		Apply( s, interaction, rest );
		s.AddInteraction( (IInteraction)interaction );
		return interaction;
	}

	/// <summary>Every field is validated before the scenario is saved, so a bad one changes nothing.</summary>
	static void Apply( Scenario s, InteractionBase target, JObject changes )
	{
		var properties = EventFields.Of( target.GetType() ).ToDictionary( p => p.Name );
		var lists = ListFields.Of( target.GetType() ).ToDictionary( f => f.Name );
		foreach ( var change in changes.Properties() )
		{
			if ( lists.TryGetValue( change.Name, out var list ) )
			{
				list.Write( target, s, change.Value );
				continue;
			}
			if ( !properties.TryGetValue( change.Name, out var property ) )
				throw new CliException( $"Unknown field \"{change.Name}\". Fields: {string.Join( ", ", properties.Keys.Concat( lists.Keys ) )}" );
			EventFields.Write( target, property, change.Value );

			var isTrigger = EventFields.TriggerFields.Contains( change.Name );
			if ( !isTrigger && !EventFields.EventNameFields.Contains( change.Name ) )
				continue;
			var names = property.GetValue( target ) switch
			{
				string one => [one],
				IEnumerable<string> many => many.ToArray(),
				_ => Array.Empty<string>(),
			};
			foreach ( var name in names )
				if ( isTrigger )
					Commands.RequireTrigger( s, name );
				else
					RequireEvent( s, change.Name, name );
		}

		Imply( target, changes );

		if ( target is ReplaceTokenInteraction replace )
			replace.replaceWithGUID = s.interactionObserver.FirstOrDefault( i => i.dataName == replace.replaceWithEvent && i.dataName != "None" )?.GUID ?? Guid.Empty;
		if ( target is TextInteraction { hasActivated: true } and not { isTokenInteraction: true, isPersistent: true } )
			throw new CliException( "hasActivated needs a persistent token: set isTokenInteraction and isPersistent too" );
		if ( target is ConditionalInteraction && target.isTokenInteraction )
			throw new CliException( "A Conditional event watches triggers; it cannot be a token event" );
		if ( target.isTokenInteraction && target.triggerName != "None" )
			throw new CliException( "A token event is started by its token, so triggerName must be None" );
		if ( target.isTokenInteraction && target.tokenType is TokenType.None or TokenType.Start )
			throw new CliException( "A token event needs a tokenType other than None or Start" );
		if ( target.isTokenInteraction && target.tokenType == TokenType.Terrain && target.terrainType == TerrainType.None )
			throw new CliException( "A Terrain token needs a terrainType" );
	}

	/// <summary>Switches that follow from what was given, unless they were given too.</summary>
	static void Imply( InteractionBase target, JObject changes )
	{
		bool Given( params string[] names ) => names.Any( changes.ContainsKey );
		if ( target is DecisionInteraction decision && Given( "choice3", "choice3Trigger" ) && !Given( "isThreeChoices" ) )
			decision.isThreeChoices = true;
		if ( target is MultiEventInteraction multi && Given( "eventList" ) && !Given( "triggerList", "usingTriggers" ) )
			multi.usingTriggers = false;
		if ( target is BranchInteraction branch && !Given( "branchTestEvent" ) )
		{
			if ( Given( "triggerIsSetTrigger", "triggerNotSetTrigger" ) && !Given( "triggerIsSet", "triggerNotSet" ) )
				branch.branchTestEvent = false;
		}
	}

	static void RequireEvent( Scenario s, string field, string name )
	{
		if ( name == "None" )
			return;
		var found = s.interactionObserver.FirstOrDefault( i => i.dataName == name )
			?? throw new CliException( $"No event named \"{name}\". Add it before referring to it" );
		if ( found is StartInteraction )
			throw new CliException( $"{field} cannot be the Starting Position" );
		if ( field is "eventToActivate" or "eventToReplace" or "replaceWithEvent" && (!found.isTokenInteraction || name.Contains( "GRP" )) )
			throw new CliException( $"{field} must be a token event outside any random group" );
		if ( field is "eventList" or "triggerIsSet" or "triggerNotSet" && (found.isTokenInteraction || name.Contains( "GRP" )) )
			throw new CliException( $"{field} cannot run \"{name}\": the app only runs events that are neither token nor group events" );
	}

	/// <summary>Tokens copy their look from their event, so keep them in step.</summary>
	static void UpdateTokens( Scenario s, InteractionBase target )
	{
		if ( !target.isTokenInteraction )
			return;
		foreach ( var token in s.chapterObserver.SelectMany( c => c.tileObserver.OfType<BaseTile>() ).SelectMany( t => t.tokenList ) )
			if ( token.triggerName == target.dataName )
				token.ApplyInteraction( (IInteraction)target );
	}

	static JObject Describe( Scenario s, IInteraction interaction )
	{
		var result = new JObject
		{
			["dataName"] = interaction.dataName,
			["interactionType"] = interaction.interactionType.ToString(),
		};
		foreach ( var property in EventFields.Of( interaction.GetType() ) )
			if ( property.Name != "dataName" )
				result[property.Name] = EventFields.Read( interaction, property );
		foreach ( var field in ListFields.Of( interaction.GetType() ) )
			result[field.Name] = field.Read( interaction, s );
		return result;
	}
}
