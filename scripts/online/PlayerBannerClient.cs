using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using OpenEsport.Core;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>Chargement et personnalisation des cartes joueur via la session du compte.</summary>
	public static class PlayerBannerClient
	{
		private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

		/// <param name="subject">La carte voulue (<see cref="CardSubject"/> : une légende ou un personnage du joueur) ; null = celle de son personnage choisi.</param>
		public static Task<(PlayerBanner Banner, string Error)> GetAsync(GameMode mode, bool? legends = null,
			long? accountId = null, string subject = null)
		{
			string route = accountId.HasValue ? $"/api/players/{accountId.Value}/banner" : "/api/banner";
			string style = legends.HasValue ? (legends.Value ? "&legends=true" : "&legends=false") : "";
			string card = subject != null ? "&subject=" + Uri.EscapeDataString(subject) : "";
			return GetAsync<PlayerBanner>($"{route}?mode={Uri.EscapeDataString(Modes.Get(mode).Key)}{style}{card}");
		}

		/// <summary>Badges débloqués, cadres, thèmes, et la présentation d'une carte (<paramref name="subject"/> dans <paramref name="mode"/> ; sans : celle de base du compte).</summary>
		public static Task<(BannerOptions Options, string Error)> GetOptionsAsync(string subject = null, GameMode? mode = null) =>
			GetAsync<BannerOptions>("/api/banner/options" + CardQuery(subject, mode));

		/// <summary>Enregistre la présentation d'une carte (<paramref name="subject"/> dans <paramref name="mode"/>), ou celle de base du compte.</summary>
		public static async Task<string> SaveAsync(BannerLoadout loadout, string subject = null, GameMode? mode = null)
		{
			var (code, body) = await AccountClient.SendAsync(HttpMethod.Put, "/api/banner" + CardQuery(subject, mode), loadout);
			return code == 204 ? null : AccountClient.ErrorOf(code, body);
		}

		private static string CardQuery(string subject, GameMode? mode) => subject != null && mode.HasValue
			? $"?subject={Uri.EscapeDataString(subject)}&mode={Uri.EscapeDataString(Modes.Get(mode.Value).Key)}" : "";

		private static async Task<(T Value, string Error)> GetAsync<T>(string route) where T : class
		{
			var (code, body) = await AccountClient.SendAsync(HttpMethod.Get, route);
			if (code != 200) return (null, AccountClient.ErrorOf(code, body));
			try
			{
				var value = JsonSerializer.Deserialize<T>(body, Json);
				if (value != null) return (value, null);
			}
			catch (JsonException) { }
			return (null, I18n.T("Réponse inattendue du service de comptes."));
		}
	}
}
