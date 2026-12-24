using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JiME;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

/// <summary>The scenario's own enemy bonuses ("modifier") and attack groups ("attacks").</summary>
public static class CustomEnemies
{
	public static readonly string[] ModifierNumbers = ["health", "armor", "sorcery", "damage", "fear", "cost"];

	public static readonly string[] ModifierFlags = ["immuneCleave", "immuneLethal", "immunePierce", "immuneSmite", "immuneStun", "immuneSunder",
		"fakeCleave", "fakeLethal", "fakePierce", "fakeSmite", "fakeStun", "fakeSunder"];

	public static readonly string[] ModifierFields = ["dataName", "name", .. ModifierNumbers, .. ModifierFlags, "applicableTo"];
	public static readonly string[] AttackGroupFields = ["dataName", "attacks"];
	public static readonly string[] AttackFields = ["text", "effect", "damage", "fear", "negate"];

	public static bool Run( string command, string kind, string[] op, Scenario s, TextReader input, TextWriter output )
	{
		string Arg( int i, string what ) => i < op.Length ? op[i] : throw new CliException( $"Missing {what}. Run yj help." );
		var modifier = kind == "modifier";
		switch ( command )
		{
			case "get":
				output.WriteLine( (modifier ? Describe( Modifier( s, Arg( 2, "name" ) ) ) : Describe( AttackGroup( s, Arg( 2, "name" ) ) )).ToString() );
				return false;
			case "add":
				var fields = Commands.ReadJson( op, input );
				var name = (string?)(fields["dataName"] ?? (modifier ? fields["name"] : null));
				if ( string.IsNullOrWhiteSpace( name ) || name == "None" )
					throw new CliException( "dataName is required" );
				RequireFree( s, modifier, name, null );
				fields.Remove( "dataName" );
				if ( modifier )
				{
					var added = new MonsterModifier( NextId( s.monsterModifierObserver.Select( m => m.id ), MonsterModifier.START_OF_CUSTOM_MODIFIERS ) )
						{ dataName = name, name = name, group = MonsterModifierGroup.Custom, triggerName = "None" };
					Apply( s, added, fields );
					s.AddMonsterModifier( added );
				}
				else
				{
					var added = new MonsterActivations( NextId( s.activationsObserver.Select( a => a.id ), MonsterActivations.START_OF_CUSTOM_ACTIVATIONS ) )
						{ dataName = name, triggerName = "None" };
					if ( !fields.ContainsKey( "attacks" ) )
						throw new CliException( "An attack group needs \"attacks\"" );
					Apply( s, added, fields );
					s.AddActivations( added );
				}
				output.WriteLine( $"Added {(modifier ? "enemy bonus" : "attack group")} \"{name}\"" );
				return true;
			case "set":
				var target = Custom( s, modifier, Arg( 2, "name" ) );
				var changes = Commands.Pairs( op.Skip( 3 ) );
				if ( changes.ContainsKey( "dataName" ) )
					throw new CliException( "Use yj rename to change a name" );
				Commands.Tracked( s, target, () => Apply( s, target, changes ) );
				output.WriteLine( "Updated" );
				return true;
			case "rename":
				var renamed = Custom( s, modifier, Arg( 2, "old name" ) );
				var newName = Arg( 3, "new name" );
				RequireFree( s, modifier, newName, renamed );
				Commands.Tracked( s, renamed, () =>
				{
					if ( renamed is MonsterModifier m )
						m.dataName = newName;
					else
						((MonsterActivations)renamed).dataName = newName;
				} );
				output.WriteLine( $"Renamed to \"{newName}\"" );
				return true;
			case "remove":
				var gone = Custom( s, modifier, Arg( 2, "name" ) );
				var users = Users( s, gone ).ToList();
				if ( users.Count > 0 && !op.Contains( "--force" ) )
					throw new CliException( $"Used by {string.Join( ", ", users )}. Add --force to remove it and those links" );
				if ( gone is MonsterModifier bonus )
					s.RemoveData( bonus );
				else
					s.RemoveData( (MonsterActivations)gone );
				output.WriteLine( "Removed" );
				return true;
			default:
				throw new CliException( $"Cannot {command} \"{kind}\"" );
		}
	}

	/// <summary>Loading gives each custom bonus on an enemy a blank stand-in; swap in the real one.</summary>
	public static void Hydrate( Scenario s )
	{
		var custom = s.monsterModifierObserver.Where( m => m.id >= MonsterModifier.START_OF_CUSTOM_MODIFIERS ).ToList();
		foreach ( var enemy in s.interactionObserver.OfType<ThreatInteraction>().SelectMany( t => t.monsterCollection ) )
			for ( var i = 0; i < enemy.modifierList.Count; i++ )
				if ( custom.FirstOrDefault( m => m.id == enemy.modifierList[i]?.id ) is { } real )
					enemy.modifierList[i] = real;
	}

	static IEnumerable<string> Users( Scenario s, object item ) =>
		s.interactionObserver.OfType<ThreatInteraction>()
			.Where( t => t.monsterCollection.Any( m => item is MonsterModifier bonus
				? m.modifierList.Any( x => x.id == bonus.id )
				: m.activationsId == ((MonsterActivations)item).id ) )
			.Select( t => $"event \"{t.dataName}\"" );

	static int NextId( IEnumerable<int> used, int first ) => Math.Max( used.DefaultIfEmpty( 0 ).Max() + 1, first );

	static void RequireFree( Scenario s, bool modifier, string name, object? self )
	{
		var taken = modifier
			? s.monsterModifierObserver.Any( m => m != self && (Same( m.name, name ) || Same( m.dataName, name )) )
			: s.activationsObserver.Any( a => a != self && Same( a.dataName, name ) );
		if ( taken )
			throw new CliException( $"\"{name}\" already exists" );
	}

	static bool Same( string? a, string b ) => b.Equals( a, StringComparison.OrdinalIgnoreCase );

	public static MonsterModifier Modifier( Scenario s, string name ) =>
		s.monsterModifierObserver.FirstOrDefault( m => !m.isEmpty && (Same( m.dataName, name ) || Same( m.name, name )) )
		?? throw new CliException( $"No enemy modifier \"{name}\". See: yj list <file> modifiers" );

	public static MonsterActivations AttackGroup( Scenario s, string name ) =>
		s.activationsObserver.FirstOrDefault( a => Same( a.dataName, name ) )
		?? throw new CliException( $"No attack group \"{name}\". See: yj list <file> attacks" );

	/// <summary>Built-in ones are recreated on every load, so changes to them would be lost.</summary>
	static object Custom( Scenario s, bool modifier, string name )
	{
		object found = modifier ? Modifier( s, name ) : AttackGroup( s, name );
		var id = found is MonsterModifier m ? m.id : ((MonsterActivations)found).id;
		return id >= MonsterModifier.START_OF_CUSTOM_MODIFIERS ? found
			: throw new CliException( $"\"{name}\" is built in and cannot be changed. Add your own instead" );
	}

	static void Apply( Scenario s, object target, JObject changes )
	{
		var fields = target is MonsterModifier ? ModifierFields : AttackGroupFields;
		foreach ( var (key, value) in changes )
		{
			if ( !fields.Contains( key ) )
				throw new CliException( $"Unknown field \"{key}\". Fields: {string.Join( ", ", fields )}" );
			if ( key == "applicableTo" )
				((MonsterModifier)target).applicableTo = EventFields.Names( key, value! ).Select( n => ListFields.Enemy( s, n ) ).ToList();
			else if ( key == "attacks" )
				SetAttacks( (MonsterActivations)target, value! );
			else
				EventFields.Write( target, target.GetType().GetProperty( key, BindingFlags.Public | BindingFlags.Instance )!, value! );
		}
	}

	static void SetAttacks( MonsterActivations group, JToken value )
	{
		if ( value.Type == JTokenType.String )
		{
			try { value = JArray.Parse( value.Value<string>()! ); }
			catch ( Newtonsoft.Json.JsonException ) { throw new CliException( "attacks is not a valid JSON list" ); }
		}
		if ( value is not JArray { Count: > 0 } array )
			throw new CliException( "attacks must be a list with at least one attack" );

		var attacks = array.Select( ( entry, i ) => Attack( entry as JObject ?? throw new CliException( "Each attack is an object" ), i + 1 ) ).ToList();
		group.activations.Clear();
		attacks.ForEach( group.activations.Add );
	}

	static MonsterActivationItem Attack( JObject spec, int number )
	{
		var unknown = spec.Properties().FirstOrDefault( p => !AttackFields.Contains( p.Name ) );
		if ( unknown != null )
			throw new CliException( $"Unknown attack field \"{unknown.Name}\". Fields: {string.Join( ", ", AttackFields )}" );

		int[] Three( string key ) =>
			spec[key] is JArray { Count: 3 } list && list.All( v => v.Type == JTokenType.Integer && (int)v >= 0 )
				? list.Select( v => (int)v ).ToArray()
				: throw new CliException( $"Each attack needs \"{key}\" as three numbers, for 1, 2 and 3 enemies, such as [2,3,4]" );

		var negate = Ability.None;
		if ( spec["negate"] is { } wanted )
		{
			var name = Enum.GetNames<Ability>().FirstOrDefault( n => Same( n, wanted.ToString() ) )
				?? throw new CliException( $"negate is one of: {string.Join( ", ", Enum.GetNames<Ability>() )}" );
			negate = Enum.Parse<Ability>( name );
		}
		var attack = new MonsterActivationItem( number )
		{
			text = (string?)spec["text"] is { Length: > 0 } text ? text : throw new CliException( "Each attack needs \"text\"" ),
			effect = (string?)spec["effect"] ?? "",
			damage = Three( "damage" ),
			fear = Three( "fear" ),
			negate = negate,
		};
		attack.UpdateValid(); // the app only picks an attack for group sizes where it does something
		return attack;
	}

	public static JObject Describe( MonsterModifier m )
	{
		var result = new JObject();
		foreach ( var field in ModifierFields )
			result[field] = field == "applicableTo"
				? new JArray( m.applicableTo.Select( t => t.ToString() ) )
				: JToken.FromObject( typeof( MonsterModifier ).GetProperty( field )!.GetValue( m ) ?? "" );
		return result;
	}

	public static JObject Describe( MonsterActivations group ) => new()
	{
		["dataName"] = group.dataName,
		["attacks"] = new JArray( group.activations.Select( a => new JObject
		{
			["text"] = a.text,
			["effect"] = a.effect,
			["damage"] = new JArray( a.damage ),
			["fear"] = new JArray( a.fear ),
			["negate"] = a.negate.ToString(),
		} ) ),
	};
}
