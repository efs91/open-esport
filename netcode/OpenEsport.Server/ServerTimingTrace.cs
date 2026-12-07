using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	/// <summary>Capture bornée en mémoire, écrite hors du fil de simulation.</summary>
	internal sealed class ServerTimingTrace : IDisposable
	{
		private readonly record struct Sample(uint Tick, MatchPhase Phase, int Humans, long Scheduled, long Begin, long AfterPoll, long BeforeSend, long End);
		private readonly Sample[] _samples;
		private readonly string _path;
		private readonly Action<string> _log;
		private readonly long _clockStart = Stopwatch.GetTimestamp();
		private readonly DateTimeOffset _utcStart = DateTimeOffset.UtcNow;
		private int _count;
		private bool _played;
		private Task _write;

		public ServerTimingTrace(string path, int tickRate, Action<string> log)
		{
			_path = Path.GetFullPath(path);
			_samples = new Sample[tickRate * 180];
			_log = log;
		}

		public void Record(uint tick, MatchPhase phase, int humans, long scheduled, long begin, long afterPoll, long beforeSend, long end)
		{
			if (_write != null || (_count == 0 && humans == 0)) return;
			_samples[_count++] = new Sample(tick, phase, humans, scheduled, begin, afterPoll, beforeSend, end);
			_played |= phase == MatchPhase.Playing;
			if (_count == _samples.Length || (_played && (phase == MatchPhase.Over || humans == 0)))
				_write = Task.Run(Save);
		}

		private double EpochMs(long timestamp) =>
			(_utcStart - DateTimeOffset.UnixEpoch).TotalMilliseconds + Stopwatch.GetElapsedTime(_clockStart, timestamp).TotalMilliseconds;

		private void Save()
		{
			try
			{
				using (var file = new StreamWriter(_path))
				{
					file.WriteLine("tick,phase,humans,scheduled_epoch_ms,tick_start_epoch_ms,after_poll_epoch_ms,snapshot_enqueue_begin_epoch_ms,tick_end_epoch_ms");
					for (int i = 0; i < _count; i++)
					{
						var s = _samples[i];
						string enqueue = s.BeforeSend == 0 ? "" : FormattableString.Invariant($"{EpochMs(s.BeforeSend):F3}");
						file.WriteLine(FormattableString.Invariant(
							$"{s.Tick},{s.Phase},{s.Humans},{EpochMs(s.Scheduled):F3},{EpochMs(s.Begin):F3},{EpochMs(s.AfterPoll):F3},{enqueue},{EpochMs(s.End):F3}"));
					}
				}
				_log($"Trace des ticks écrite : {_path} ({_count} ticks)");
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				_log("Impossible d'écrire la trace des ticks : " + e.Message);
			}
		}

		public void Dispose()
		{
			if (_write != null) _write.GetAwaiter().GetResult();
			else if (_count > 0) Save();
		}
	}
}
