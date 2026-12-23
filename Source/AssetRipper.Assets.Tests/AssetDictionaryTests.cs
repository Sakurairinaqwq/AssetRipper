using AssetRipper.Assets.Generics;

namespace AssetRipper.Assets.Tests;

internal class AssetDictionaryTests
{
	private sealed class MutableReference
	{
		public MutableReference() { }
	}

	[Test]
	public async Task FailedAddDoesNotAppendPair()
	{
		AssetDictionary<MutableReference, int> keyDictionary = new();
		await Assert.ThrowsAsync<NotSupportedException>(() => Task.Run(() => keyDictionary.Add(new MutableReference(), 1)));
		await Assert.That(keyDictionary.Count).IsEqualTo(0);
		await Assert.That(keyDictionary.Capacity).IsEqualTo(0);

		AssetDictionary<int, MutableReference> valueDictionary = new();
		await Assert.ThrowsAsync<NotSupportedException>(() => Task.Run(() => valueDictionary.Add(1, new MutableReference())));
		await Assert.That(valueDictionary.Count).IsEqualTo(0);
		await Assert.That(valueDictionary.Capacity).IsEqualTo(0);
	}

	[Test]
	public async Task FailedSettersLeaveExistingPairUnchanged()
	{
		AssetDictionary<MutableReference, int> keyDictionary = new();
		AssetPair<MutableReference, int> keyPair = keyDictionary.AddNew();
		MutableReference originalKey = keyPair.Key;

		await Assert.ThrowsAsync<NotSupportedException>(() => Task.Run(() => keyDictionary.SetKey(0, new MutableReference())));
		await Assert.That(keyDictionary.Count).IsEqualTo(1);
		await Assert.That(keyDictionary.GetKey(0)).IsSameReferenceAs(originalKey);

		AssetDictionary<int, MutableReference> valueDictionary = new();
		AssetPair<int, MutableReference> valuePair = valueDictionary.AddNew();
		MutableReference originalValue = valuePair.Value;

		await Assert.ThrowsAsync<NotSupportedException>(() => Task.Run(() => valueDictionary.SetValue(0, new MutableReference())));
		await Assert.That(valueDictionary.Count).IsEqualTo(1);
		await Assert.That(valueDictionary.GetValue(0)).IsSameReferenceAs(originalValue);
	}

	[Test]
	public async Task AddAllowsDuplicateKeysAndPreservesInsertionOrder()
	{
		AssetDictionary<char, int> dictionary = new();
		dictionary.Add('d', 1);
		dictionary.Add('d', 2);

		await Assert.That(dictionary.Count).IsEqualTo(2);
		await Assert.That(dictionary.GetKey(0)).IsEqualTo('d');
		await Assert.That(dictionary.GetValue(0)).IsEqualTo(1);
		await Assert.That(dictionary.GetKey(1)).IsEqualTo('d');
		await Assert.That(dictionary.GetValue(1)).IsEqualTo(2);
		bool hasUniqueKey = dictionary.TryGetSinglePairForKey('d', out AccessPairBase<char, int>? keyPair);
		await Assert.That(hasUniqueKey).IsFalse();
		await Assert.That(keyPair).IsNull();

		AssetDictionary<char, int> valueDictionary = new();
		valueDictionary.Add('a', 5);
		valueDictionary.Add('b', 5);
		bool hasUniqueValue = valueDictionary.TryGetSinglePairForValue(5, out AccessPairBase<char, int>? valuePair);
		await Assert.That(hasUniqueValue).IsFalse();
		await Assert.That(valuePair).IsNull();
	}

	[Test]
	public async Task IndexerReplacesUniqueKeyAndAddsMissingKey()
	{
		AssetDictionary<char, int> dictionary = new();
		dictionary['e'] = 1;

		await Assert.That(dictionary.Count).IsEqualTo(1);
		dictionary['e'] = 2;
		await Assert.That(dictionary.Count).IsEqualTo(1);
		await Assert.That(dictionary.GetValue(0)).IsEqualTo(2);

		dictionary['n'] = 3;
		await Assert.That(dictionary.Count).IsEqualTo(2);
		await Assert.That(dictionary['n']).IsEqualTo(3);
	}

	[Test]
	public async Task IndexerThrowsForDuplicateKeysWithoutAppendingThirdPair()
	{
		AssetDictionary<char, int> dictionary = new();
		dictionary.Add('d', 1);
		dictionary.Add('d', 2);

		await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => dictionary['d'] = 3));
		await Assert.That(dictionary.Count).IsEqualTo(2);
		await Assert.That(dictionary.GetValue(0)).IsEqualTo(1);
		await Assert.That(dictionary.GetValue(1)).IsEqualTo(2);
	}
}
