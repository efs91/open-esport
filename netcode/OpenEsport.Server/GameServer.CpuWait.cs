using System;
using System.IO;

namespace OpenEsport.Server
{
	/// <summary>
	/// Pour les ticks trop longs (Linux seulement) : combien de temps le fil du serveur a attendu un processeur (/proc/thread-self/schedstat),
	/// et combien le conteneur a été bridé par sa limite de processeurs (cgroup cpu.stat, throttled_usec). Si l'un des deux explique le retard,
	/// ce n'est pas le code du jeu qui est lent : le serveur n'avait pas la main.
	/// </summary>
	public sealed partial class GameServer
	{
		private static readonly bool Linux = OperatingSystem.IsLinux();
		private long _waitAtTickStart = -1;
		private long _throttledAtLastLag = -1;

		/// <summary>Début de tick : temps d'attente cumulé du fil (ns).</summary>
		private void MarkCpuWait()
		{
			if (Linux) _waitAtTickStart = ThreadWaitNs();
		}

		/// <summary>Pour la ligne [lag] : attente d'un processeur pendant ce tick, et bridage du conteneur depuis la ligne précédente.</summary>
		private string CpuWaitReport()
		{
			if (!Linux) return "";
			long wait = ThreadWaitNs();
			string s = wait >= 0 && _waitAtTickStart >= 0 ? $" | attente d'un processeur pendant le tick : {(wait - _waitAtTickStart) / 1e6:F1} ms" : "";
			long thr = ThrottledUs();
			if (thr >= 0)
			{
				if (_throttledAtLastLag >= 0) s += $" | bridage du conteneur depuis la ligne précédente : {(thr - _throttledAtLastLag) / 1000.0:F1} ms";
				_throttledAtLastLag = thr;
			}
			return s;
		}

		private static long ThreadWaitNs()
		{
			try
			{
				var parts = File.ReadAllText("/proc/thread-self/schedstat").Split(' ');
				return parts.Length >= 2 && long.TryParse(parts[1], out long w) ? w : -1;
			}
			catch { return -1; }
		}

		private static long ThrottledUs()
		{
			try
			{
				foreach (var line in File.ReadLines("/sys/fs/cgroup/cpu.stat"))
					if (line.StartsWith("throttled_usec ") && long.TryParse(line.AsSpan(15), out long v)) return v;
			}
			catch { }
			return -1;
		}
	}
}
