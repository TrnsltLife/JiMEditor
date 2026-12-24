using System;
using System.IO;
using JiME;
using Newtonsoft.Json;

namespace JiMEditor.Cli;

/// <summary>A message for the person or agent running the tool; no stack trace wanted.</summary>
public sealed class CliException( string message ) : Exception( message );

public static class ScenarioFile
{
	/// <summary>
	/// Same steps as the editor's loader, without its message boxes, which need a running UI.
	/// </summary>
	public static Scenario Load( string path )
	{
		if ( !File.Exists( path ) )
			throw new CliException( $"No such file: {path}" );
		try
		{
			var fm = JsonConvert.DeserializeObject<FileManager>( File.ReadAllText( path ) )!;
			fm.fileName = Path.GetFileName( path );
			var scenario = Scenario.CreateInstance( fm );
			CustomEnemies.Hydrate( scenario );
			CampaignCommands.AddCampaignTriggers( scenario, path );
			return scenario;
		}
		catch ( Exception e )
		{
			throw new CliException( $"Could not read {path}: {e.Message}" );
		}
	}

	/// <summary>Keeps the previous version as <c>.bak</c>, and never leaves a half-written file.</summary>
	public static void Save( Scenario scenario, string path )
	{
		var full = Path.GetFullPath( path );
		var staging = Directory.CreateDirectory( Path.Combine( Path.GetDirectoryName( full )!, ".yj-tmp-" + Guid.NewGuid().ToString( "N" ) ) );
		try
		{
			var temp = Path.Combine( staging.FullName, Path.GetFileName( full ) );
			if ( !FileManager.TryWriteScenarioToPath( scenario, temp, updateScenarioAfterWrite: false, out var error ) )
				throw new CliException( "Could not save: " + error );
			if ( File.Exists( full ) )
				File.Copy( full, full + ".bak", overwrite: true );
			File.Move( temp, full, overwrite: true );
		}
		finally
		{
			staging.Delete( recursive: true );
		}
	}
}
