using System;
using System.IO;
using Godot;
using OpenEsport.Core;

namespace Openesport.Online
{
	public partial class OnlineGame
	{
		private MotionTrace _motionTrace;

		private sealed class MotionTrace : IDisposable
		{
			private readonly GameClient _client;
			private readonly StreamWriter _writer;

			private MotionTrace(GameClient client, StreamWriter writer)
			{
				_client = client;
				_writer = writer;
				_client.SnapshotApplied += Snapshot;
			}

			public static MotionTrace Open(GameClient client)
			{
				if (System.Environment.GetEnvironmentVariable("OE_MOTION_TRACE") != "1") return null;
				string path = ProjectSettings.GlobalizePath("user://motion-" + Guid.NewGuid().ToString("N") + ".csv");
				try
				{
					var writer = new StreamWriter(path, append: false, System.Text.Encoding.UTF8, bufferSize: 64 * 1024);
					var trace = new MotionTrace(client, writer);
					trace.Write("elapsed_ms,kind,player,server_tick,seq,render_tick,ping_ms,frame_ms,x,y,z");
					GD.Print("Trace mouvement : " + path);
					return trace;
				}
				catch (Exception e) when (e is IOException or UnauthorizedAccessException)
				{
					GD.PushWarning("Trace mouvement : " + e.Message);
					return null;
				}
			}

			private void Snapshot(uint tick, ushort seq, bool own, ushort ack, EntityState[] states)
			{
				double ms = Time.GetTicksUsec() / 1000.0;
				Write(FormattableString.Invariant($"{ms:F3},packet,-1,{tick},{seq},,{_client.Ping},,,,"));
				foreach (var state in states)
				{
					if (state.Kind != EntityKind.Player || state.Id == _client.PlayerId) continue;
					var q = _client.Quant;
					Write(FormattableString.Invariant(
						$"{ms:F3},snapshot,{state.Id},{tick},{seq},,{_client.Ping},,{q.DX(state.X):R},{q.DY(state.Y):R},{q.DZ(state.Z):R}"));
				}
			}

			public void Render(ushort id, float alpha, Vector3 pos, float delta)
			{
				if (_closed) return;
				Write(FormattableString.Invariant(
					$"{Time.GetTicksUsec() / 1000.0:F3},render,{id},{_client.LatestEntityTick(id)},,{_client.RenderTick + alpha:F3},{_client.Ping},{delta * 1000f:F3},{pos.X:R},{pos.Y:R},{pos.Z:R}"));
			}

			private bool _closed;

			private void Write(string line)
			{
				if (_closed) return;
				try { _writer.WriteLine(line); }
				catch (IOException e) { GD.PushWarning("Trace mouvement : " + e.Message); Dispose(); }
			}

			public void Dispose()
			{
				if (_closed) return;
				_closed = true;
				_client.SnapshotApplied -= Snapshot;
				try { _writer.Dispose(); }
				catch (IOException e) { GD.PushWarning("Trace mouvement : " + e.Message); }
			}
		}
	}
}
