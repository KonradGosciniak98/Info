using System;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace InfoInfo.Infrastructure
{
	public static class EnumExtensions
	{
		// Zwraca nazwę opisową wartości typu wyliczeniowego.
		public static string GetDisplayName<TEnum>(this TEnum value)
				where TEnum : struct, Enum
		{
			string? name = Enum.GetName(value);

			// Wartość nie ma odpowiadającego jej elementu typu enum.
			if (name is null)
			{
				return "Nieznana wartość";
			}

			// Odczytanie atrybutu Display przypisanego do elementu enum.
			var display = typeof(TEnum)
					.GetField(name)?
					.GetCustomAttribute<DisplayAttribute>();

			// Jeżeli brak nazwy opisowej, zwracamy nazwę elementu enum.
			return display?.GetName() ?? name;
		}
	}
}
