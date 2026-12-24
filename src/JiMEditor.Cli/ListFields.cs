using System;
using System.Collections.Generic;
using System.Linq;
using JiME;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

/// <summary>Fields whose saved form (ids, flags) is turned into something readable.</summary>
static class ListFields
{
	public record Field( string Name, Func<object, Scenario, JToken> Read, Action<object, Scenario, JToken> Write );

	const int MaxGroupSize = 3; // the editor's limit

	public static IEnumerable<Field> Of( Type type )
	{
		if ( type == typeof( ThreatInteraction ) )
		{
			yield return new( "enemies", ReadEnemies, WriteEnemies );
			yield return new( "groups", ReadGroups, WriteGroups );
		}
		if ( type == typeof( ItemInteraction ) )
			yield return new( "items",
				( t, _ ) => new JArray( ((ItemInteraction)t).itemList.Select( i => i.dataName ) ),
				( t, s, value ) =>
				{
					var picked = Pick( s, value, "items", "item", Items.list, i => i.id, i => i.dataName, i => i.collection );
					var list = ((ItemInteraction)t).itemList;
					list.Clear();
					picked.ForEach( list.Add );
				} );
		if ( type == typeof( TitleInteraction ) )
			yield return new( "titles",
				( t, _ ) => new JArray( ((TitleInteraction)t).titleList.Select( i => i.dataName ) ),
				( t, s, value ) =>
				{
					var picked = Pick( s, value, "titles", "title", Titles.list, i => i.id, i => i.dataName, i => i.collection );
					var list = ((TitleInteraction)t).titleList;
					list.Clear();
					picked.ForEach( list.Add );
				} );
	}

	static List<T> Pick<T>( Scenario s, JToken value, string field, string what, IEnumerable<T> all,
		Func<T, int> id, Func<T, string> name, Func<T, int> collection ) =>
		EventFields.Names( field, value ).Select( text =>
		{
			var matches = all.Where( x => id( x ) != 0 && (id( x ).ToString() == text || text.Equals( name( x ), StringComparison.OrdinalIgnoreCase )) ).ToList();
			if ( matches.Count == 0 )
				throw new CliException( $"No {what} \"{text}\". See: yj catalog {field}" );
			if ( matches.Count > 1 )
				throw new CliException( $"More than one {what} is called \"{text}\"; use its id: {string.Join( ", ", matches.Select( id ) )}" );
			RequireCollection( s, Collection.FromID( collection( matches[0] ) ), name( matches[0] ) );
			return matches[0];
		} ).ToList();

	static void RequireCollection( Scenario s, Collection? collection, string what )
	{
		if ( collection != null && collection != Collection.NONE && !s.collectionObserver.Contains( collection ) )
			throw new CliException( $"{what} is from {collection.Name}. Add it: yj set <file> scenario collections=\"...,{collection.Name}\"" );
	}

	public static MonsterType Enemy( Scenario s, string text )
	{
		var match = Enum.GetValues<MonsterType>().Where( m => m.ToString().Equals( text, StringComparison.OrdinalIgnoreCase ) ).ToList();
		if ( match.Count == 0 || Collection.MONSTERS().All( m => m.id != (int)match[0] ) )
			throw new CliException( $"No enemy \"{text}\". See: yj catalog monsters" );
		RequireCollection( s, Collection.FromMonsterTypeId( (int)match[0] ), text );
		return match[0];
	}

	static JToken ReadEnemies( object target, Scenario s )
	{
		var included = ((ThreatInteraction)target).includedEnemies;
		return new JArray( Collection.MONSTERS().Where( ( _, i ) => i < included.Length && included[i] ).Select( m => ((MonsterType)m.id).ToString() ) );
	}

	static void WriteEnemies( object target, Scenario s, JToken value )
	{
		var wanted = EventFields.Names( "enemies", value ).Select( n => (int)Enemy( s, n ) ).ToHashSet();
		var threat = (ThreatInteraction)target;
		var all = Collection.MONSTERS();
		threat.includedEnemies = all.Select( m => wanted.Contains( m.id ) ).ToArray();
	}

	/// <summary>Group settings and the saved properties they set.</summary>
	public static readonly Dictionary<string, string> GroupNumbers = new()
	{
		["health"] = "health", ["shield"] = "shieldValue", ["sorcery"] = "sorceryValue", ["damage"] = "damage",
		["moveA"] = "moveA", ["moveB"] = "moveB", ["loreReward"] = "loreReward", ["randomModifiers"] = "randomizedModifiersCount",
	};

	static JToken ReadGroups( object target, Scenario s ) =>
		new JArray( ((ThreatInteraction)target).monsterCollection.Select( m => new JObject
		{
			["enemy"] = ((MonsterType)m.id).ToString(),
			["name"] = m.dataName,
			["count"] = m.count,
			["health"] = m.health,
			["shield"] = m.shieldValue,
			["sorcery"] = m.sorceryValue,
			["damage"] = m.damage,
			["easy"] = m.isEasy,
			["normal"] = m.isNormal,
			["hard"] = m.isHard,
			["modifiers"] = new JArray( m.modifierList.Select( x => x.name ) ),
			["attacks"] = s.activationsObserver.FirstOrDefault( a => a.id == m.activationsId )?.dataName,
		} ) );

	static void WriteGroups( object target, Scenario s, JToken value )
	{
		if ( value.Type == JTokenType.String )
		{
			try { value = JArray.Parse( value.Value<string>()! ); }
			catch ( Newtonsoft.Json.JsonException ) { throw new CliException( "groups is not a valid JSON list" ); }
		}
		if ( value is not JArray array )
			throw new CliException( "groups must be a list" );

		var threat = (ThreatInteraction)target;
		var groups = array.Select( entry => Group( s, entry as JObject ?? throw new CliException( "Each group is an object with \"enemy\"" ) ) ).ToList();
		threat.monsterCollection.Clear();
		for ( var i = 0; i < groups.Count; i++ )
		{
			groups[i].index = i + 1;
			threat.AddMonster( groups[i] );
		}
	}

	static Monster Group( Scenario s, JObject spec )
	{
		var type = Enemy( s, (string?)spec["enemy"] ?? throw new CliException( "Each group needs \"enemy\"" ) );
		var m = new Monster( (int)type ) { activationsId = (int)type, count = 1, isEasy = true, isNormal = true, isHard = true, defaultStats = true };

		foreach ( var (key, value) in spec )
		{
			int Number() => int.TryParse( value!.ToString(), out var n ) && n >= 0 ? n : throw new CliException( $"Group {key} must be a number" );
			bool Flag() => bool.TryParse( value!.ToString(), out var b ) ? b : throw new CliException( $"Group {key} must be true or false" );
			switch ( key )
			{
				case "enemy": break;
				case "name": m.dataName = value!.ToString(); break;
				case "count":
					m.count = Number();
					if ( m.count is < 1 or > MaxGroupSize )
						throw new CliException( $"Group count must be 1 to {MaxGroupSize}" );
					break;
				case "easy": m.isEasy = Flag(); break;
				case "normal": m.isNormal = Flag(); break;
				case "hard": m.isHard = Flag(); break;
				case "ranged": m.isRanged = Flag(); m.defaultStats = false; break;
				case "attacks": m.activationsId = CustomEnemies.AttackGroup( s, value!.ToString() ).id; break;
				case "modifiers":
					foreach ( var name in EventFields.Names( "modifiers", value! ) )
						m.modifierList.Add( CustomEnemies.Modifier( s, name ) );
					m.updateElite();
					break;
				default:
					if ( !GroupNumbers.TryGetValue( key, out var property ) )
						throw new CliException( $"Unknown group setting \"{key}\". Settings: enemy, name, count, easy, normal, hard, ranged, modifiers, attacks, {string.Join( ", ", GroupNumbers.Keys )}" );
					typeof( Monster ).GetProperty( property )!.SetValue( m, Number() );
					if ( key is not ("loreReward" or "randomModifiers") )
						m.defaultStats = false;
					break;
			}
		}
		return m;
	}
}
