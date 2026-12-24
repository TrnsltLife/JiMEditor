using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using JiME;
using Newtonsoft.Json;

namespace JiMEditor.Cli;

/// <summary>Translations, exchanged in the same file format as the editor's translation export and import.</summary>
public static class TranslationCommands
{
	public static bool Run( string[] op, Scenario s, TextWriter output )
	{
		string Arg( int i, string what ) => i < op.Length ? op[i] : throw new CliException( $"Missing {what}. Run yj help." );
		Translation Existing( string code ) => s.translationObserver.FirstOrDefault( t => t.dataName == code )
			?? throw new CliException( $"No translation \"{code}\"" );

		switch ( Arg( 1, "translation command" ) )
		{
			case "list":
			{
				var originals = Originals( s );
				foreach ( var t in s.translationObserver )
				{
					var items = Items( t );
					var missing = originals.Keys.Count( k => !items.ContainsKey( k ) || string.IsNullOrEmpty( items[k].text ) );
					var review = originals.Keys.Count( k => items.TryGetValue( k, out var i ) && !string.IsNullOrEmpty( i.text ) && !i.translationOK );
					output.WriteLine( $"{t.dataName} ({t.langName}): {originals.Count} texts, {missing} missing, {review} to review" );
				}
				return false;
			}
			case "export":
			{
				var code = Arg( 2, "language code such as de" );
				var todo = op.Contains( "--missing" );
				var target = op.Skip( 3 ).FirstOrDefault( a => a != "--missing" );
				var translation = s.translationObserver.FirstOrDefault( t => t.dataName == code );
				var items = translation == null ? new Dictionary<string, TranslationItem>() : Items( translation );
				var rows = Originals( s ).Values
					.Where( o => !todo || !items.TryGetValue( o.key, out var i ) || string.IsNullOrEmpty( i.text ) || !i.translationOK )
					.Select( o => new TranslationItemForExport( o.key, o.text, items.TryGetValue( o.key, out var i ) ? i.text : "" ) )
					.ToList();
				var json = JsonConvert.SerializeObject( new TranslationForExport( code, translation?.langName ?? LanguageName( code ), rows ), Formatting.Indented );
				if ( target == null )
					output.WriteLine( json );
				else
				{
					File.WriteAllText( target, json );
					output.WriteLine( $"Wrote {rows.Count} texts to {target}" );
				}
				return false;
			}
			case "import":
			{
				var source = Arg( 2, "translation file" );
				TranslationForExport file;
				try { file = JsonConvert.DeserializeObject<TranslationForExport>( File.ReadAllText( source ) )!; }
				catch ( Exception e ) when ( e is JsonException or IOException ) { throw new CliException( $"Could not read {source}: {e.Message}" ); }
				if ( string.IsNullOrWhiteSpace( file?.dataName ) )
					throw new CliException( "The file needs \"dataName\" with the language code" );

				var originals = Originals( s );
				var given = file.translationItems.Where( i => !string.IsNullOrEmpty( i.text ) ).ToList();
				var unknown = given.Where( i => !originals.ContainsKey( i.key ) ).Select( i => i.key ).ToList();
				if ( unknown.Count > 0 )
					throw new CliException( $"{unknown.Count} keys are not in this scenario, such as \"{unknown[0]}\". Export again" );

				var translation = s.translationObserver.FirstOrDefault( t => t.dataName == file.dataName );
				if ( translation == null )
				{
					translation = new Translation( file.dataName ) { langName = file.langName ?? LanguageName( file.dataName ) };
					s.AddTranslation( translation );
				}
				var items = Items( translation );
				foreach ( var row in given )
				{
					if ( items.TryGetValue( row.key, out var item ) )
					{
						item.text = row.text;
						item.translationOK = true;
					}
					else
						translation.translationItems.Add( items[row.key] = new TranslationItem( row.key, row.text, true ) );
				}
				output.WriteLine( $"Imported {given.Count} texts into {translation.dataName}" );
				return true;
			}
			case "remove":
				s.RemoveData( Existing( Arg( 2, "language code" ) ) );
				output.WriteLine( "Removed translation" );
				return true;
			default:
				throw new CliException( "Expected translation list, export, import or remove" );
		}
	}

	/// <summary>Every text a player sees, by key.</summary>
	static Dictionary<string, TranslationItem> Originals( Scenario s ) => s.CollectTranslationItemsAsDictionary();

	static Dictionary<string, TranslationItem> Items( Translation t ) =>
		t.translationItems.GroupBy( i => i.key ).ToDictionary( g => g.Key, g => g.First() );

	static string LanguageName( string code )
	{
		try { return CultureInfo.GetCultureInfo( code ).EnglishName; }
		catch ( CultureNotFoundException ) { return code; }
	}
}
