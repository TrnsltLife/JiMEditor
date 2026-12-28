using System.Collections.Generic;
using System.Linq;
using JiME;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

/// <summary>
/// Problems that follow from how the companion app (Your Journey) processes triggers and threat,
/// which the editor's error checker does not look for.
/// </summary>
public static class FlowCheck
{
	public static List<string> Run( Scenario s )
	{
		var warnings = new List<string>();

		// For a trigger that is not "multi", the app stops at the first kind of listener it finds.
		var listeners = new List<(string Trigger, string Listener)>();
		foreach ( var chapter in s.chapterObserver )
		{
			listeners.Add( (chapter.triggeredBy, $"tile block \"{chapter.dataName}\"") );
			foreach ( var tile in chapter.tileObserver.OfType<BaseTile>() )
				listeners.AddRange( tile.tokenList.Select( t => (t.triggeredByName, $"a token on tile {tile.idNumber}{tile.tileSide}") ) );
		}
		foreach ( var o in s.objectiveObserver.Where( o => !o.isEmpty ) )
		{
			listeners.Add( (o.triggeredByName, $"start of objective \"{o.dataName}\"") );
			listeners.Add( (o.triggerName, $"completion of objective \"{o.dataName}\"") );
		}
		listeners.AddRange( s.interactionObserver.Where( i => !i.isTokenInteraction && i.interactionType != InteractionType.Conditional )
			.Select( i => (i.triggerName, $"event \"{i.dataName}\"") ) );
		listeners.AddRange( s.resolutionObserver.Where( r => !r.isEmpty ).Select( r => (r.triggerName, $"resolution \"{r.dataName}\"") ) );

		var multi = s.triggersObserver.Where( t => t.isMultiTrigger ).Select( t => t.dataName ).ToHashSet();
		foreach ( var group in listeners.Where( l => !string.IsNullOrEmpty( l.Trigger ) && l.Trigger != "None" ).GroupBy( l => l.Trigger ) )
		{
			var names = group.Select( l => l.Listener ).Distinct().ToList();
			// Several events on one trigger is a deliberate "pick one at random".
			if ( names.Count < 2 || multi.Contains( group.Key ) || names.All( n => n.StartsWith( "event " ) ) )
				continue;
			warnings.Add( $"Trigger \"{group.Key}\" is not a multi-trigger, so only one of these will react: {string.Join( "; ", names )}." );
		}

		var thresholds = s.threatObserver.Select( t => t.threshold ).ToList();
		if ( !s.threatNotUsed && thresholds.Count > 0 )
		{
			if ( !thresholds.SequenceEqual( thresholds.OrderBy( t => t ) ) )
				warnings.Add( "Threat thresholds are not in ascending order; a high one listed early blocks those after it." );
			if ( thresholds.Any( t => t > s.threatMax ) )
				warnings.Add( $"A threat threshold is above the maximum of {s.threatMax} and can never be reached." );
		}

		CheckMap( s, warnings );
		CheckUnplacedEvents( s, warnings );
		CheckThreats( s, warnings );
		CheckReplacements( s, warnings );

		return warnings;
	}

	static void CheckMap( Scenario s, List<string> warnings )
	{
		var start = s.chapterObserver.FirstOrDefault( c => c.dataName == "Start" );
		var startTiles = start?.tileObserver.OfType<BaseTile>().ToList();
		if ( startTiles is { Count: > 0 } && !startTiles.Any( t => t.isStartTile ) )
			warnings.Add( "No tile in the Start block has the Starting Position." );
		if ( start is { isPreExplored: true } )
			foreach ( var tile in startTiles!.Where( t => t.triggerName != "None" ) )
				warnings.Add( $"Tile {tile.idNumber}{tile.tileSide} fires \"{tile.triggerName}\" when explored, but the Start block begins explored." );
	}

	static void CheckThreats( Scenario s, List<string> warnings )
	{
		if ( !s.threatNotUsed )
			foreach ( var threat in s.threatObserver )
			{
				var target = s.interactionObserver.FirstOrDefault( i => i.dataName == threat.triggerName );
				if ( threat.triggerName != "None" && target is null or { isTokenInteraction: true }
					&& !s.triggersObserver.Any( t => t.dataName == threat.triggerName ) )
					warnings.Add( $"Threat threshold {threat.threshold} names \"{threat.triggerName}\", which it cannot run." );
			}
		foreach ( var taint in s.interactionObserver.OfType<CorruptionInteraction>() )
			if ( taint.corruptionTarget == CorruptionTarget.NONE )
				warnings.Add( $"Corruption event \"{taint.dataName}\" has corruptionTarget NONE, so it affects no one." );
		foreach ( var fight in s.interactionObserver.OfType<ThreatInteraction>() )
			if ( fight.monsterCollection.Count == 0 && !fight.includedEnemies.Any( on => on ) )
				warnings.Add( $"Threat event \"{fight.dataName}\" has no enemy groups and no enemy types for a random pool." );
	}

	/// <summary>The app swaps only a token that is still on the board.</summary>
	static void CheckReplacements( Scenario s, List<string> warnings )
	{
		foreach ( var replace in s.interactionObserver.OfType<ReplaceTokenInteraction>() )
		{
			var target = s.interactionObserver.FirstOrDefault( i => i.dataName == replace.eventToReplace );
			if ( target is { isTokenInteraction: true } and not PersistentTokenInteraction and not PersistentInteractionBase { isPersistent: true } )
				warnings.Add( $"Replace event \"{replace.dataName}\" does nothing to the token of \"{target.dataName}\" if players have already used it up. Set isPersistent on \"{target.dataName}\" to keep its token." );
		}
	}

	/// <summary>A token event that no token, group or other event refers to can never happen.</summary>
	static void CheckUnplacedEvents( Scenario s, List<string> warnings )
	{
		var saved = JObject.Parse( JsonConvert.SerializeObject( new FileManager( s ) ) );
		var references = saved.Descendants().OfType<JValue>()
			.Where( v => v.Type == JTokenType.String && !(v.Parent is JProperty { Name: "dataName" or "GUID" }) )
			.Select( v => (string)v! )
			.ToHashSet();
		foreach ( var e in s.interactionObserver.Where( e => e.isTokenInteraction && e.interactionType != InteractionType.Start ) )
			if ( !e.dataName.Contains( "GRP" ) && !e.dataName.StartsWith( "Terrain: " ) // built in
				&& !references.Contains( e.dataName ) && !references.Contains( e.GUID.ToString() ) )
				warnings.Add( $"Token event \"{e.dataName}\" is not on any token, so it can never happen." );
	}
}
