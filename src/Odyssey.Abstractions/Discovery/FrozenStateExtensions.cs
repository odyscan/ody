namespace Odyssey.Abstractions.Discovery;

public static class FrozenStateExtensions
{
    extension(IEnumerable<bool> frozenFlags)
    {
        /// <summary>The <see cref="FrozenState"/> of these per-occurrence exact-version flags.</summary>
        public FrozenState ToFrozenState()
        {
            var any = false;
            var anyExact = false;
            var allExact = true;

            foreach (var isExact in frozenFlags)
            {
                any = true;
                if (isExact)
                    anyExact = true;
                else
                    allExact = false;
            }

            if (!any || !anyExact)
                return FrozenState.None;

            return allExact ? FrozenState.Frozen : FrozenState.Partial;
        }
    }
}
