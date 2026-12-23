using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JiME;

namespace JiMEditor.Cli;

public enum RefKind { Trigger, Event }

/// <summary>
/// The one list of places where the scenario refers to a trigger or an event by name.
/// Looking up, renaming and deleting all go through it.
/// </summary>
public static class References
{
	/// <summary>
	/// Visits every reference. <paramref name="map"/> gets the kind, the name and who holds it, and returns
	/// the name to keep, a new name, or null to drop the reference.
	/// </summary>
	public static void Visit( Scenario s, Func<RefKind, string, string, string?> map )
	{
		void One( RefKind kind, string? value, string owner, Action<string> set )
		{
			if ( string.IsNullOrEmpty( value ) || value == "None" )
				return;
			var next = map( kind, value, owner );
			if ( next != value )
				set( next ?? "None" );
		}
		void Many( RefKind kind, ObservableCollection<string> list, string owner )
		{
			for ( var i = list.Count - 1; i >= 0; i-- )
			{
				if ( string.IsNullOrEmpty( list[i] ) || list[i] == "None" )
					continue;
				var next = map( kind, list[i], owner );
				if ( next == null )
					list.RemoveAt( i );
				else if ( next != list[i] )
					list[i] = next;
			}
		}
		void T( string? value, string owner, Action<string> set ) => One( RefKind.Trigger, value, owner, set );
		void E( string? value, string owner, Action<string> set ) => One( RefKind.Event, value, owner, set );

		foreach ( var item in s.interactionObserver.OfType<InteractionBase>() )
		{
			var o = $"event \"{item.dataName}\"";
			T( item.triggerName, o, v => item.triggerName = v );
			T( item.triggerAfterName, o, v => item.triggerAfterName = v );
			switch ( item )
			{
				case TestInteraction t:
					T( t.successTrigger, o, v => t.successTrigger = v );
					T( t.failTrigger, o, v => t.failTrigger = v );
					break;
				case DecisionInteraction d:
					T( d.choice1Trigger, o, v => d.choice1Trigger = v );
					T( d.choice2Trigger, o, v => d.choice2Trigger = v );
					T( d.choice3Trigger, o, v => d.choice3Trigger = v );
					break;
				case DialogInteraction d:
					T( d.c1Trigger, o, v => d.c1Trigger = v );
					T( d.c2Trigger, o, v => d.c2Trigger = v );
					T( d.c3Trigger, o, v => d.c3Trigger = v );
					break;
				case ThreatInteraction t:
					T( t.triggerDefeatedName, o, v => t.triggerDefeatedName = v );
					break;
				case ConditionalInteraction c:
					T( c.finishedTrigger, o, v => c.finishedTrigger = v );
					Many( RefKind.Trigger, c.triggerList, o );
					break;
				case MultiEventInteraction m:
					Many( RefKind.Trigger, m.triggerList, o );
					Many( RefKind.Event, m.eventList, o );
					break;
				case BranchInteraction b:
					T( b.triggerTest, o, v => b.triggerTest = v );
					T( b.triggerIsSetTrigger, o, v => b.triggerIsSetTrigger = v );
					T( b.triggerNotSetTrigger, o, v => b.triggerNotSetTrigger = v );
					E( b.triggerIsSet, o, v => b.triggerIsSet = v );
					E( b.triggerNotSet, o, v => b.triggerNotSet = v );
					break;
				case PersistentTokenInteraction p:
					T( p.alternativeTextTrigger, o, v => p.alternativeTextTrigger = v );
					E( p.eventToActivate, o, v => p.eventToActivate = v );
					break;
				case ReplaceTokenInteraction r:
					E( r.eventToReplace, o, v => r.eventToReplace = v );
					E( r.replaceWithEvent, o, v => r.replaceWithEvent = v );
					break;
				case ItemInteraction i:
					T( i.fallbackTrigger, o, v => i.fallbackTrigger = v );
					break;
				case TitleInteraction i:
					T( i.fallbackTrigger, o, v => i.fallbackTrigger = v );
					break;
			}
		}

		foreach ( var c in s.chapterObserver )
		{
			var o = $"tile block \"{c.dataName}\"";
			T( c.triggerName, o, v => c.triggerName = v );
			T( c.triggeredBy, o, v => c.triggeredBy = v );
			T( c.exploreTrigger, o, v => c.exploreTrigger = v );
			T( c.exploredAllTilesTrigger, o, v => c.exploredAllTilesTrigger = v );
			foreach ( var tile in c.tileObserver.OfType<BaseTile>() )
			{
				var at = $"tile {tile.idNumber}{tile.tileSide} in \"{c.dataName}\"";
				T( tile.triggerName, at, v => tile.triggerName = v );
				foreach ( var token in tile.tokenList.ToList() )
				{
					T( token.triggeredByName, "a token on " + at, v => token.triggeredByName = v );
					E( token.triggerName, "a token on " + at, v =>
					{
						// A token without its event is nothing, so it goes too.
						if ( v == "None" )
							tile.tokenList.Remove( token );
						else
							token.triggerName = v;
					} );
				}
			}
		}

		foreach ( var objective in s.objectiveObserver )
		{
			var o = $"objective \"{objective.dataName}\"";
			T( objective.triggerName, o, v => objective.triggerName = v );
			T( objective.nextTrigger, o, v => objective.nextTrigger = v );
			T( objective.triggeredByName, o, v => objective.triggeredByName = v );
		}

		foreach ( var r in s.resolutionObserver )
			T( r.triggerName, $"resolution \"{r.dataName}\"", v => r.triggerName = v );

		foreach ( var threat in s.threatObserver )
		{
			// The editor offers events here, though the app would also accept a trigger.
			var kind = s.interactionObserver.Any( i => i.dataName == threat.triggerName ) ? RefKind.Event : RefKind.Trigger;
			One( kind, threat.triggerName, $"threat threshold {threat.threshold}", v => threat.triggerName = v );
		}
	}

	public static List<string> To( Scenario s, RefKind kind, string name )
	{
		var owners = new List<string>();
		Visit( s, ( k, value, owner ) =>
		{
			if ( k == kind && value == name )
				owners.Add( owner );
			return value;
		} );
		return owners.Distinct().ToList();
	}

	public static void Replace( Scenario s, RefKind kind, string name, string? replacement ) =>
		Visit( s, ( k, value, _ ) => k == kind && value == name ? replacement : value );
}
