using AssetRipper.Processing.AnimatorControllers;

namespace AssetRipper.Tests;

internal sealed class AnimatorControllerTransitionTests2
{
	[Test]
	[Arguments("Base.Child", "Base.Child", true)]
	[Arguments("Base.Child.Nested", "Base.Child", true)]
	[Arguments("Base.Childish", "Base.Child", false)]
	[Arguments("Base.Other.Child", "Base.Child", false)]
	[Arguments("Base.Child", "", true)]
	[Arguments("", "", true)]
	[Arguments("", "Base", false)]
	public async Task StateMachinePathRestrictionMatchesWholePathSegments(string path, string possibleAncestor, bool expected)
	{
		bool result = AnimatorStateMachineContext.IsSameOrNestedStateMachinePath(path, possibleAncestor);

		await Assert.That(result).IsEqualTo(expected);
	}
}
