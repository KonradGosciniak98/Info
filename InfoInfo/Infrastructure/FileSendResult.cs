using System.Diagnostics.CodeAnalysis;

namespace InfoInfo.Infrastructure
{
	public sealed class FileSendResult
	{
		// Informacja o powodzeniu operacji
		[MemberNotNullWhen(true, nameof(Name))]
		[MemberNotNullWhen(false, nameof(Error))]
		public bool Success { get; }

		// Nazwa pliku zapisanego na serwerze
		public string? Name { get; }

		// Komunikat błędu
		public string? Error { get; }

		private FileSendResult(
				bool success,
				string? name,
				string? error)
		{
			Success = success;
			Name = name;
			Error = error;
		}

		// Utworzenie wyniku zakończonego powodzeniem
		public static FileSendResult Ok(string name)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);

			return new FileSendResult(true, name, null);
		}

		// Utworzenie wyniku zakończonego niepowodzeniem
		public static FileSendResult Fail(string error)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(error);

			return new FileSendResult(false, null, error);
		}
	}
}
