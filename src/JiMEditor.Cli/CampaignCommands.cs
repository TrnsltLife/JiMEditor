using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JiME;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JiMEditor.Cli;

/// <summary>
/// A campaign is a folder named after its id, holding <c>{id}.json</c> and the scenarios, as the
/// editor's campaign window keeps it.
/// </summary>
public static class CampaignCommands
{
	const string TriggerSuffix = " [CMPN]"; // the editor's marker for campaign triggers

	static readonly string[] Fields = ["campaignName", "campaignVersion", "description", "storyText", "startWithTrinkets", "startWithMounts"];

	public static int Run( string[] args, TextWriter output )
	{
		string Arg( int i, string what ) => i < args.Length ? args[i] : throw new CliException( $"Missing {what}. Run yj help." );
		var action = Arg( 1, "campaign command" );

		if ( action == "new" )
		{
			var parent = Arg( 2, "folder to create the campaign in" );
			if ( Arg( 3, "--name" ) != "--name" )
				throw new CliException( "Expected --name \"Title\"" );
			var created = new Campaign { campaignName = Arg( 4, "title" ) };
			var target = Path.Combine( parent, created.campaignGUID.ToString(), created.campaignGUID + ".json" );
			Directory.CreateDirectory( Path.GetDirectoryName( target )! );
			Save( created, target );
			output.WriteLine( "Created " + target );
			return 0;
		}

		var file = Arg( 2, "campaign .json file" );
		var campaign = Load( file );
		var folder = Path.GetDirectoryName( Path.GetFullPath( file ) )!;
		string InFolder( CampaignItem item ) => Path.Combine( folder, item.fileName );
		CampaignItem Listed( string name ) =>
			campaign.scenarioCollection.FirstOrDefault( c => c.fileName.Equals( name, StringComparison.OrdinalIgnoreCase ) )
			?? throw new CliException( $"The campaign has no scenario \"{name}\"" );

		switch ( action )
		{
			case "show":
				var shown = new JObject();
				foreach ( var field in Fields )
					shown[field] = JToken.FromObject( typeof( Campaign ).GetProperty( field )!.GetValue( campaign ) ?? "" );
				shown["coverImage"] = CoverImage.Describe( campaign.coverImage );
				shown["scenarios"] = new JArray( campaign.scenarioCollection.Select( c => c.fileName ) );
				shown["triggers"] = new JArray( campaign.triggerCollection.Select( t => t.dataName ) );
				output.WriteLine( shown.ToString() );
				return 0;

			case "set":
				foreach ( var (key, value) in Commands.Pairs( args.Skip( 3 ) ) )
				{
					if ( key == "coverImage" )
					{
						campaign.coverImage = CoverImage.Read( value!.ToString() );
						continue;
					}
					if ( !Fields.Contains( key ) )
						throw new CliException( $"Unknown field \"{key}\". Fields: {string.Join( ", ", Fields )}, coverImage" );
					EventFields.Write( campaign, typeof( Campaign ).GetProperty( key )!, value! );
				}
				break;

			case "add":
			{
				var source = Arg( 3, "scenario file" );
				var scenario = ScenarioFile.Load( source );
				var name = Path.GetFileName( source );
				var destination = Path.Combine( folder, name );
				if ( campaign.scenarioCollection.Any( c => c.fileName.Equals( name, StringComparison.OrdinalIgnoreCase ) ) || File.Exists( destination ) )
					throw new CliException( $"The campaign already has \"{name}\"" );
				scenario.campaignGUID = campaign.campaignGUID;
				scenario.projectType = ProjectType.Campaign;
				ScenarioFile.Save( scenario, destination );
				campaign.scenarioCollection.Add( new CampaignItem { fileName = name, scenarioName = scenario.scenarioName } );
				output.WriteLine( $"Copied to {destination}. Edit that copy from now on" );
				break;
			}

			case "remove":
			{
				var item = Listed( Arg( 3, "scenario file name" ) );
				var moved = Path.Combine( Path.GetDirectoryName( folder )!, item.fileName );
				if ( File.Exists( moved ) )
					throw new CliException( $"{moved} already exists" );
				if ( File.Exists( InFolder( item ) ) )
				{
					var scenario = ScenarioFile.Load( InFolder( item ) );
					scenario.campaignGUID = Guid.Empty;
					scenario.projectType = ProjectType.Standalone;
					ScenarioFile.Save( scenario, moved );
					File.Delete( InFolder( item ) );
					output.WriteLine( "Moved out to " + moved );
				}
				campaign.scenarioCollection.Remove( item );
				break;
			}

			case "order":
			{
				var wanted = args.Skip( 3 ).Select( Listed ).ToList();
				if ( wanted.Distinct().Count() != campaign.scenarioCollection.Count || wanted.Count != campaign.scenarioCollection.Count )
					throw new CliException( "Name every scenario once, in the order they are played" );
				campaign.scenarioCollection.Clear();
				wanted.ForEach( campaign.scenarioCollection.Add );
				break;
			}

			case "trigger":
			{
				var verb = Arg( 3, "add or remove" );
				var name = Arg( 4, "trigger name" );
				if ( !name.EndsWith( TriggerSuffix ) )
					name += TriggerSuffix;
				var existing = campaign.triggerCollection.FirstOrDefault( t => t.dataName == name );
				if ( verb == "add" )
				{
					if ( existing != null )
						throw new CliException( $"\"{name}\" already exists" );
					campaign.triggerCollection.Add( new Trigger( name ) { isCampaignTrigger = true, isMultiTrigger = true } );
					output.WriteLine( $"Added \"{name}\"" );
				}
				else if ( verb == "remove" )
				{
					if ( existing == null )
						throw new CliException( $"No campaign trigger \"{name}\"" );
					var users = campaign.scenarioCollection.Where( c => File.Exists( InFolder( c ) ) )
						.Where( c => References.To( ScenarioFile.Load( InFolder( c ) ), RefKind.Trigger, name ).Count > 0 )
						.Select( c => c.fileName ).ToList();
					if ( users.Count > 0 )
						throw new CliException( $"\"{name}\" is used in {string.Join( ", ", users )}. Change those first" );
					campaign.triggerCollection.Remove( existing );
				}
				else
					throw new CliException( "Expected trigger add or remove" );
				break;
			}

			case "check":
			{
				var result = 0;
				foreach ( var item in campaign.scenarioCollection )
				{
					output.WriteLine( $"== {item.fileName}" );
					if ( File.Exists( InFolder( item ) ) )
						result |= Commands.Check( ScenarioFile.Load( InFolder( item ) ), output );
					else
					{
						output.WriteLine( "The file is missing" );
						result = 1;
					}
				}
				return result;
			}

			case "package":
			{
				if ( string.IsNullOrWhiteSpace( campaign.campaignName ) || campaign.scenarioCollection.Count == 0 )
					throw new CliException( "A package needs a campaignName and at least one scenario" );
				var missing = campaign.scenarioCollection.FirstOrDefault( c => !File.Exists( InFolder( c ) ) );
				if ( missing != null )
					throw new CliException( $"{missing.fileName} is missing" );
				var name = string.Concat( (campaign.campaignName.Trim() + campaign.campaignVersion?.Trim())
					.Select( c => Path.GetInvalidFileNameChars().Contains( c ) ? '_' : c ) );
				var zip = Path.Combine( folder, name + ".zip" );
				File.Delete( zip );
				using ( var archive = ZipFile.Open( zip, ZipArchiveMode.Create ) )
				{
					archive.CreateEntryFromFile( file, campaign.campaignGUID + ".json" );
					foreach ( var item in campaign.scenarioCollection )
						archive.CreateEntryFromFile( InFolder( item ), item.fileName );
				}
				output.WriteLine( "Created " + zip );
				return 0;
			}

			default:
				throw new CliException( $"Unknown campaign command \"{action}\"" );
		}

		Save( campaign, file );
		output.WriteLine( "Saved the campaign" );
		return 0;
	}

	public static Campaign Load( string path )
	{
		if ( !File.Exists( path ) )
			throw new CliException( $"No such file: {path}" );
		try
		{
			return JsonConvert.DeserializeObject<Campaign>( File.ReadAllText( path ) )!;
		}
		catch ( JsonException e )
		{
			throw new CliException( $"Could not read {path}: {e.Message}" );
		}
	}

	static void Save( Campaign campaign, string path )
	{
		campaign.fileVersion = Utils.formatVersion;
		if ( File.Exists( path ) )
			File.Copy( path, path + ".bak", overwrite: true );
		File.WriteAllText( path, JsonConvert.SerializeObject( campaign, Formatting.Indented ) );
	}

	/// <summary>Campaign triggers live in the campaign file; a scenario sees them but never saves them.</summary>
	public static void AddCampaignTriggers( Scenario s, string scenarioPath )
	{
		if ( s.campaignGUID == Guid.Empty )
			return;
		var path = Path.Combine( Path.GetDirectoryName( Path.GetFullPath( scenarioPath ) )!, s.campaignGUID + ".json" );
		if ( !File.Exists( path ) )
			return;
		foreach ( var trigger in Load( path ).triggerCollection )
			if ( !s.triggersObserver.Any( t => t.dataName == trigger.dataName ) )
			{
				trigger.isCampaignTrigger = true;
				s.triggersObserver.Add( trigger );
			}
	}
}
