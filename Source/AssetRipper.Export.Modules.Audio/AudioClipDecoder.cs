using AssetRipper.SourceGenerated.Classes.ClassID_83;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.NativeEnums.Fmod;
using AssetRipper.IO.Files.ResourceFiles;
using Fmod5Sharp;
using Fmod5Sharp.FmodTypes;
using Fmod5Sharp.Util;

namespace AssetRipper.Export.Modules.Audio;

public static class AudioClipDecoder
{
	public static bool CanDecode(IAudioClip audioClip, [NotNullWhen(false)] out string? message)
	{
		if (audioClip.Has_Type())
		{
			if (HasAudioData(audioClip))
			{
				message = null;
				return true;
			}

			message = $"Can't decode audio clip '{audioClip.Name}' with default decoder because its audio data could not be found.";
			return false;
		}

		if (!TryGetAudioSignatureData(audioClip, out byte[]? signatureData))
		{
			message = $"Can't decode audio clip '{audioClip.Name}' with default decoder because its audio data could not be found.";
			return false;
		}

		if (TryGetRawExtension(signatureData, out _))
		{
			message = null;
			return true;
		}

		if (CheckMagic(signatureData, "FSB5"u8))
		{
			// FSB parsing and sample decoding are intentionally deferred to TryDecode. Collection
			// discovery can visit every clip, so parsing here would repeat the full work during export.
			message = null;
			return true;
		}

		message = CreateUnrecognizedMessage(signatureData);
		return false;
	}

	private static bool TryGetAudioSignatureData(IAudioClip audioClip, [NotNullWhen(true)] out byte[]? signatureData)
	{
		const int MaximumSignatureOffset = 1084;
		if (audioClip.Has_AudioData() && audioClip.AudioData.Length > 0)
		{
			byte[] audioData = audioClip.AudioData;
			int signatureLength = int.Min(audioData.Length, MaximumSignatureOffset);
			if (signatureLength == audioData.Length)
			{
				signatureData = audioData;
			}
			else
			{
				signatureData = audioData.AsSpan(0, signatureLength).ToArray();
			}
			return true;
		}

		if (!audioClip.Has_Resource() || audioClip.Resource is not { } resource
			|| !resource.CheckIntegrity(audioClip.Collection)
			|| resource.Source is null)
		{
			signatureData = null;
			return false;
		}

		ResourceFile? resourceFile = audioClip.Collection.Bundle.ResolveResource(resource.Source.String);
		if (resourceFile is null || resource.Offset > long.MaxValue || resource.Size > long.MaxValue)
		{
			signatureData = null;
			return false;
		}

		int signatureSize = (int)ulong.Min(resource.Size, MaximumSignatureOffset);
		signatureData = new byte[signatureSize];
		long originalPosition = resourceFile.Stream.Position;
		try
		{
			resourceFile.Stream.Position = (long)resource.Offset;
			resourceFile.Stream.ReadExactly(signatureData);
			return signatureData.Length > 0;
		}
		catch (IOException)
		{
			signatureData = null;
			return false;
		}
		finally
		{
			resourceFile.Stream.Position = originalPosition;
		}
	}

	private static bool HasAudioData(IAudioClip audioClip)
	{
		return (audioClip.Has_AudioData() && audioClip.AudioData.Length > 0)
			|| (audioClip.Has_Resource() && audioClip.Resource is not null && audioClip.Resource.IsSet() && audioClip.Resource.Size > 0 && audioClip.Resource.CheckIntegrity(audioClip.Collection));
	}

	public static bool TryDecode(
		IAudioClip audioClip,
		[NotNullWhen(true)] out byte[]? decodedData,
		[NotNullWhen(true)] out string? fileExtension,
		[NotNullWhen(false)] out string? message)
	{
		byte[] rawData = audioClip.GetAudioData();

		if (rawData.Length == 0)
		{
			decodedData = null;
			fileExtension = null;
			message = $"Can't decode audio clip '{audioClip.Name}' with default decoder because its audio data could not be found.";
			return false;
		}

		if (audioClip.Has_Type())
		{
			fileExtension = audioClip.GetSoundType().ToRawExtension();
			decodedData = rawData;
			message = null;
			return true;
		}
		else if (CheckMagic(rawData, "FSB5"u8))
		{
			FmodAudioType audioType = (FmodAudioType)uint.MaxValue;
			try
			{
				if (FsbLoader.TryLoadFsbFromByteArray(rawData, out FmodSoundBank? fsbData) && fsbData is not null)
				{
					audioType = fsbData.Header.AudioType;
					if (!audioType.IsSupported())
					{
						decodedData = null;
						fileExtension = null;
						message = $"Can't decode audio clip '{audioClip.Name}' with Fmod5Sharp because it's '{audioType}' encoded.";
						return false;
					}

					if (fsbData.Samples.Count != 1)
					{
						decodedData = null;
						fileExtension = null;
						message = $"Can't decode audio clip '{audioClip.Name}' with Fmod5Sharp because it contains {fsbData.Samples.Count} samples instead of one.";
						return false;
					}

					if (fsbData.Samples[0].RebuildAsStandardFileFormat(out decodedData, out fileExtension))
					{
						message = null;
						return true;
					}

					decodedData = null;
					fileExtension = null;
					message = $"Fmod5Sharp could not rebuild the '{audioType}' audio in clip '{audioClip.Name}'.";
					return false;
				}
			}
			catch (Exception ex)
			{
				decodedData = null;
				fileExtension = null;
				message = $"Failed to convert audio ({audioType})\n{ex}";
				return false;
			}
		}
		else if (TryGetRawExtension(rawData, out fileExtension))
		{
			decodedData = rawData;
			message = null;
			return true;
		}

		decodedData = null;
		fileExtension = null;
		message = CreateUnrecognizedMessage(rawData);
		return false;
	}

	private static bool TryGetRawExtension(ReadOnlySpan<byte> rawData, [NotNullWhen(true)] out string? fileExtension)
	{
		if (CheckMagic(rawData, "OggS"u8))
		{
			fileExtension = FmodSoundType.Oggvorbis.ToRawExtension();
			return true;
		}
		if (CheckMagic(rawData, "IMPM"u8))
		{
			fileExtension = FmodSoundType.It.ToRawExtension();
			return true;
		}
		if (CheckMagic(rawData, "Extended Module: "u8))
		{
			fileExtension = FmodSoundType.Xm.ToRawExtension();
			return true;
		}
		// https://moddingwiki.shikadi.net/wiki/S3M_Format
		if (CheckMagic(rawData, "SCRM"u8, 44))
		{
			fileExtension = FmodSoundType.S3m.ToRawExtension();
			return true;
		}
		// https://www.aes.id.au/modformat.html
		if (
			CheckMagic(rawData, "M.K."u8, 1080) ||
			CheckMagic(rawData, "M!K!"u8, 1080) ||
			CheckMagic(rawData, "FLT4"u8, 1080) ||
			CheckMagic(rawData, "FLT8"u8, 1080) ||
			CheckMagic(rawData, "4CHN"u8, 1080) ||
			CheckMagic(rawData, "6CHN"u8, 1080) ||
			CheckMagic(rawData, "8CHN"u8, 1080) ||
			IsExtendedModSignature(rawData))
		{
			fileExtension = FmodSoundType.Mod.ToRawExtension();
			return true;
		}

		fileExtension = null;
		return false;
	}

	private static bool IsExtendedModSignature(ReadOnlySpan<byte> data)
	{
		const int SignatureOffset = 1080;
		if (data.Length < SignatureOffset + 4)
		{
			return false;
		}

		ReadOnlySpan<byte> signature = data.Slice(SignatureOffset, 4);
		if (signature.SequenceEqual("M&K!"u8) || signature.SequenceEqual("N.T."u8)
			|| signature.SequenceEqual("CD61"u8) || signature.SequenceEqual("CD81"u8)
			|| signature.SequenceEqual("OKTA"u8) || signature.SequenceEqual("OCTA"u8)
			|| signature.SequenceEqual("WARD"u8))
		{
			return true;
		}

		if (signature[..3].SequenceEqual("TDZ"u8) && signature[3] is >= (byte)'1' and <= (byte)'9')
		{
			return true;
		}

		if (signature[..2].SequenceEqual("FA"u8) && signature[2] == (byte)'0'
			&& signature[3] is (byte)'4' or (byte)'6' or (byte)'8')
		{
			return true;
		}

		bool hasSingleDigitChannelCount = signature[0] is >= (byte)'1' and <= (byte)'9';
		if (hasSingleDigitChannelCount && signature[1..].SequenceEqual("CHN"u8))
		{
			return true;
		}

		if (hasSingleDigitChannelCount && signature[1] is >= (byte)'0' and <= (byte)'9'
			&& (signature[2..].SequenceEqual("CH"u8) || signature[2..].SequenceEqual("CN"u8)))
		{
			return true;
		}

		return (signature[..3].SequenceEqual("EXO"u8) || signature[..3].SequenceEqual("FLT"u8))
			&& (signature[3] is (byte)'4' or (byte)'8');
	}

	private static string CreateUnrecognizedMessage(ReadOnlySpan<byte> rawData)
	{
		Span<char> asciiCharacters = stackalloc char[4];
		CopyPrintable(rawData, asciiCharacters);
		Span<char> hexCharacters = stackalloc char[8];
		CopyHex(rawData, hexCharacters);
		return $"Failed to convert audio starting with '{asciiCharacters}' ({hexCharacters})";
	}

	private static bool CheckMagic(ReadOnlySpan<byte> data, ReadOnlySpan<byte> magic, int startIndex = 0)
	{
		if (startIndex < 0 || startIndex > data.Length - magic.Length)
		{
			return false;
		}
		return data.Slice(startIndex, magic.Length).SequenceEqual(magic);
	}

	private static void CopyPrintable(ReadOnlySpan<byte> data, Span<char> characters)
	{
		const char FillCharacter = 'Ø';
		characters.Fill(FillCharacter);
		for (int i = 0; i < data.Length && i < characters.Length; i++)
		{
			char c = (char)data[i];
			if (IsAsciiPrintable(c) && c != '\t')
			{
				characters[i] = c;
			}
		}

		static bool IsAsciiPrintable(char c) => c >= (char)32 && c <= (char)126;
	}

	private static void CopyHex(ReadOnlySpan<byte> data, Span<char> characters)
	{
		ReadOnlySpan<char> hexCharacterLookup = ['0', '1', '2', '3', '4', '5', '6', '7', '8', '9', 'A', 'B', 'C', 'D', 'E', 'F'];
		const char FillCharacter = '0';
		characters.Fill(FillCharacter);
		for (int i = 0; i < data.Length && i < characters.Length / 2; i++)
		{
			byte b = data[i];
			int upper = (b & 0xF0) >> 4;
			characters[2 * i] = hexCharacterLookup[upper];
			int lower = b & 0x0F;
			characters[2 * i + 1] = hexCharacterLookup[lower];
		}
	}
}
