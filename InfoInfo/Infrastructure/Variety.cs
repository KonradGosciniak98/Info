namespace InfoInfo.Infrastructure
{
	public static class Variety
	{
		// Zwraca odpowiednią formę wyrazu w zależności od liczby elementów.
		public static string Phrase(
				string one,
				string twofour,
				string others,
				int count)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(count);

			return count switch
			{
				1 => one,

				_ when count % 10 is >= 2 and <= 4 &&
							 count % 100 is not (>= 12 and <= 14)
						=> twofour,

				_ => others
			};
		}
	}
}
