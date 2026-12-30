using Amazon.S3.Model;

using AobaCore.Models;

using MaybeError.Errors;

using MongoDB.Bson;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace AobaCore.ThumbnailGeneration;

public class Text
{
	public static async Task<Maybe<Stream>> GenerateThumbnailAsync(string filePath, ThumbnailSize size, MediaMetadata meta, CancellationToken cancellationToken = default)
	{
		var (w, h) = size.GetThumbnailSize(meta.Dimensions);
		var outFile = $"/tmp/{ObjectId.GenerateNewId()}.png";
		try
		{
			var processInfo = new ProcessStartInfo
			{
				FileName = "silicon",
				RedirectStandardError = true,
				RedirectStandardOutput = true,
			};
			var args = $"--pad-horiz 0 --pad-vert 0 --no-window-controls --no-round-corner --font \"Hack=10\" --output {outFile}".Split(' ');
			processInfo.ArgumentList.Add(filePath);
			var langArg = DetectLanguage(Path.GetExtension(filePath));
			args = [.. langArg, .. args];
			foreach (var arg in args)
				processInfo.ArgumentList.Add(arg);

			var process = Process.Start(processInfo);

			if (process == null)
				return new Error("Failed to start silicon");

			await process.WaitForExitAsync(cancellationToken);

			var stdOut = await process.StandardOutput.ReadToEndAsync(cancellationToken);
			var errOut = await process.StandardError.ReadToEndAsync(cancellationToken);

			if (!File.Exists(outFile))
				return new Error("Failed to generate image", stdOut, errOut);

			var outMeta = await Image.GetMetadataAsync(outFile, cancellationToken);
			var convert = Image.GenerateThumbnail(outFile, size, outMeta);
			if (convert.HasError)
				File.Delete(outFile);
			return convert;
		}
		catch (Exception ex)
		{
			return ex;
		}
		finally
		{
			File.Delete(outFile);
		}
	}

	private static string[] DetectLanguage(string ext)
	{
		var lang = ext[1..];
		if (lang == null)
			return [];
		return ["--language", lang];
	}
}