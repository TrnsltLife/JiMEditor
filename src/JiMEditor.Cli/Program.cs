using System;
using JiMEditor.Cli;

Console.OutputEncoding = System.Text.Encoding.UTF8;
return Commands.Run( args, Console.In, Console.Out, Console.Error );
