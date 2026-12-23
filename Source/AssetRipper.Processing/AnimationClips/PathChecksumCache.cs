using AssetRipper.Assets;
using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Metadata;
using AssetRipper.Checksum;
using AssetRipper.Import.Structure.Assembly;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.SerializationLogic;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_111;
using AssetRipper.SourceGenerated.Classes.ClassID_115;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Classes.ClassID_90;
using AssetRipper.SourceGenerated.Classes.ClassID_95;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Processing.AnimationClips;

/// <summary>
/// Attempts to recover field paths from <see cref="uint"/> hash values.
/// </summary>
/// <remarks>
/// Replicates Unity CRC32 checksum usage for field names and paths.
/// </remarks>
public readonly struct PathChecksumCache
{
	public PathChecksumCache(GameData gameData)
	{
		this.assemblyManager = gameData.AssemblyManager;
		BuildPathsCache(gameData.GameBundle);
	}

	private readonly Dictionary<string, uint> cachedPropertyNames = new() { { string.Empty, 0 } };
	private readonly Dictionary<uint, string> cachedChecksums = new() { { 0, string.Empty } };
	private readonly HashSet<uint> ambiguousChecksums = new();
	private readonly HashSet<AssetInfo> processedAssets = new();
	private readonly HashSet<AssetInfo> indexedHierarchyRoots = new();
	private readonly IAssemblyManager assemblyManager;

	internal int IndexedHierarchyRootCount => indexedHierarchyRoots.Count;

	private void AddAnimatorPathsToCache(IAnimator animator)
	{
		IAvatar? avatar = animator.AvatarP;
		if (avatar != null)
		{
			AddAvatarTOS(avatar);
		}

		if (animator.Has_HasTransformHierarchy() && !animator.HasTransformHierarchy)
		{
			return;
		}

		IGameObject? gameObject = animator.GameObjectP;
		if (gameObject is null)
		{
			return;
		}
		AddGameObjectPathsToCache(gameObject, string.Empty);
	}

	private void AddGameObjectPathsToCache(IGameObject parent, string parentPath)
	{
		// Animator and legacy Animation components can share the same hierarchy root.
		// All paths are root-relative, so indexing that same root again cannot add any paths.
		if (!indexedHierarchyRoots.Add(parent.AssetInfo))
		{
			return;
		}

		HashSet<AssetInfo> ancestors = new() { parent.AssetInfo };
		Stack<HierarchyFrame> pending = new();
		pending.Push(new(parent.AssetInfo, parent.GetTransform(), parentPath, 0));
		while (pending.TryPop(out HierarchyFrame frame))
		{
			if (frame.NextChild >= frame.Transform.Children_C4P.Count)
			{
				ancestors.Remove(frame.AssetInfo);
				continue;
			}

			pending.Push(frame with { NextChild = frame.NextChild + 1 });
			IGameObject? child = frame.Transform.Children_C4P[frame.NextChild]?.GameObject_C4P;
			if (child is null)
			{
				continue;
			}

			string path = string.IsNullOrEmpty(frame.Path)
				? child.Name
				: $"{frame.Path}/{child.Name}";
			AddKeys(Crc32Algorithm.HashUTF8(path), path);

			// Track only the current ancestry so shared subtrees are still indexed under
			// each valid path while cycles stop at the same point as the recursive walk.
			if (ancestors.Add(child.AssetInfo))
			{
				pending.Push(new(child.AssetInfo, child.GetTransform(), path, 0));
			}
		}
	}

	private readonly record struct HierarchyFrame(AssetInfo AssetInfo, ITransform Transform, string Path, int NextChild);

	private void AddAnimationPathsToCache(IAnimation animation)
	{
		IGameObject? go = animation.GameObjectP;
		if (go is null)
		{
			return;
		}
		AddGameObjectPathsToCache(go, string.Empty);
	}

	private void AddAvatarTOS(IAvatar avatar)
	{
		foreach ((uint key, Utf8String value) in avatar.TOS)
		{
			AddKeys(key, value);
		}
	}

	private void BuildPathsCache(GameBundle bundle)
	{
		foreach (IUnityObjectBase asset in bundle.FetchAssets())
		{
			switch (asset)
			{
				case IAvatar avatar:
					AddAvatarTOS(avatar);
					break;
				case IAnimator animator:
					AddAnimatorPathsToCache(animator);
					break;
				case IAnimation animation:
					AddAnimationPathsToCache(animation);
					break;
			}
		}
	}

	public uint Add(string path)
	{
		if (cachedPropertyNames.TryGetValue(path, out uint value))
		{
			return value;
		}

		uint output = Crc32Algorithm.HashUTF8(path);

		AddKeys(output, path);
		return output;
	}

	public void Add(IMonoScript script)
	{
		if (!processedAssets.Add(script.AssetInfo))
		{
			return;
		}

		SerializableType? behaviour = script.GetBehaviourType(assemblyManager);

		if (behaviour is null)
		{
			return;
		}

		for (int f = 0; f < behaviour.Fields.Count; f++)
		{
			SerializableType.Field field = behaviour.Fields[f];
			AddFieldRecursively(field);
		}
	}

	private void AddFieldRecursively(SerializableType.Field field, string path = "", int depth = 0)
	{
		// Time out if we go too deeply to prevent infinite recursion
		if (depth > 10)
		{
			return;
		}

		if (field.Type.IsPrimitive())
		{
			// Only primitive fields can be animated.
			Add($"{path}{field.Name}");
		}
		else
		{
			string basePath = $"{path}{field.Name}.";
			for (int i = 0; i < field.Type.Fields.Count; i++)
			{
				AddFieldRecursively(field.Type.Fields[i], basePath, depth + 1);
			}
		}
	}

	public bool TryGetPath(uint identifier, [NotNullWhen(true)] out string? path)
	{
		if (ambiguousChecksums.Contains(identifier))
		{
			path = null;
			return false;
		}

		return cachedChecksums.TryGetValue(identifier, out path);
	}

	public void Reset()
	{
		cachedPropertyNames.Clear();
		cachedChecksums.Clear();
		ambiguousChecksums.Clear();
		processedAssets.Clear();
		indexedHierarchyRoots.Clear();
	}

	private void AddKeys(uint checksum, string propertyName)
	{
		cachedPropertyNames[propertyName] = checksum;
		if (ambiguousChecksums.Contains(checksum))
		{
			return;
		}

		if (cachedChecksums.TryGetValue(checksum, out string? existingPath) && !StringComparer.Ordinal.Equals(existingPath, propertyName))
		{
			cachedChecksums.Remove(checksum);
			ambiguousChecksums.Add(checksum);
		}
		else
		{
			cachedChecksums[checksum] = propertyName;
		}
	}
}
