using System;
using System.Collections.Generic;
using System.IO;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;
using UnityEngine;

namespace Polaris
{
    // A listen host and up to three peers over Relay or LAN. One ordered stream per peer
    // keeps deployment, interactions, settlement and the next lobby in sequence.
    internal sealed class PartyWire : IDisposable
    {
        internal const ushort Port = 7777;
        const int Limit = 24576;
        NetworkDriver driver;
        NetworkPipeline channel;
        readonly List<Link> links = new();
        readonly bool host;
        internal bool Relayed { get; }
        internal RelayConnectionStatus RelayStatus => driver.GetRelayConnectionStatus();
        internal Action<Link> Joined, Left;
        internal Action<Link, BinaryReader> Received;
        internal Action<Link, byte[]> Voice;
        readonly byte[] voicePacket=new byte[RadioSignal.Bytes];
        internal Func<bool> Accept;

        internal sealed class Link
        {
            internal NetworkConnection connection;
            internal readonly Queue<byte[]> queue = new();
            internal int slot;
            internal bool closing;
            float allowance=12,last;
            internal bool AllowVoice(float now)
            {
                allowance=Mathf.Min(12,allowance+(now-last)*60);
                last=now;
                if (allowance<1) return false;
                allowance--;
                return true;
            }
            public void Send(byte[] data, bool replaceable = false)
            {
                if (replaceable && queue.Count != 0) return;
                if (queue.Count >= 64 || data.Length > Limit) { closing = true; return; }
                queue.Enqueue(data);
            }
        }

        internal PartyWire(bool listen, string address, bool loopbackOnly = false, RelayServerData? relay = null)
        {
            host = listen;
            Relayed = relay.HasValue;
            var settings = new NetworkSettings(Unity.Collections.Allocator.Temp);
            try
            {
                settings.WithFragmentationStageParameters(payloadCapacity: Limit);
                if (relay is RelayServerData data) settings.WithRelayParameters(ref data);
                driver = NetworkDriver.Create(settings);
            }
            finally { settings.Dispose(); }
            try
            {
                channel = driver.CreatePipeline(typeof(FragmentationPipelineStage), typeof(ReliableSequencedPipelineStage));
                if (host)
                {
                    var bind = loopbackOnly ? NetworkEndpoint.LoopbackIpv4 : NetworkEndpoint.AnyIpv4;
                    // Relay uses an outbound connection and a system-assigned local port.
                    if (driver.Bind(Relayed ? bind : bind.WithPort(Port)) != 0 || driver.Listen() != 0)
                        throw new IOException(Relayed ? "Could not open the internet room." :
                            "UDP 7777 is busy. Close the other room and retry.");
                }
                else
                {
                    NetworkConnection connection;
                    if (Relayed) connection = driver.Connect();
                    else if (address.Length > 48 || !NetworkEndpoint.TryParse(address, Port, out var endpoint, NetworkFamily.Ipv4))
                        throw new IOException("Enter the host's IPv4 address.");
                    else connection = driver.Connect(endpoint);
                    if (!connection.IsCreated) throw new IOException("Could not connect.");
                    links.Add(new Link { connection = connection });
                }
            }
            catch { driver.Dispose(); throw; }
        }

        // Never queue or retransmit speech behind reliable world updates.
        internal void SendVoice(Link peer,byte[] packet)
        {
            if (peer==null || peer.closing || packet.Length!=RadioSignal.Bytes) return;
            if (driver.BeginSend(NetworkPipeline.Null,peer.connection,out var writer,packet.Length)!=0) return;
            if (!writer.WriteBytes(packet.AsSpan())) { driver.AbortSend(writer); return; }
            driver.EndSend(writer);
        }

        public void Tick()
        {
            driver.ScheduleUpdate().Complete();
            if (host)
            {
                NetworkConnection c;
                while ((c = driver.Accept()).IsCreated)
                {
                    if (links.Count >= 3 || !Accept()) { driver.Disconnect(c); continue; }
                    var peer = new Link { connection = c };
                    links.Add(peer);
                    Joined(peer);
                }
            }
            for (int i = links.Count - 1; i >= 0; --i)
            {
                var peer = links[i];
                for (int budget = 0; budget < 96 && !peer.closing; ++budget)
                {
                    var type = peer.connection.PopEvent(driver, out var stream,out var pipeline);
                    if (type == NetworkEvent.Type.Empty) break;
                    if (type == NetworkEvent.Type.Connect) Joined(peer);
                    if (type == NetworkEvent.Type.Disconnect) peer.closing = true;
                    if (type != NetworkEvent.Type.Data) continue;
                    if (pipeline.Equals(NetworkPipeline.Null))
                    {
                        if (stream.Length!=voicePacket.Length || (host && !peer.AllowVoice(Time.realtimeSinceStartup))) continue;
                        stream.ReadBytes(voicePacket.AsSpan());
                        Voice?.Invoke(peer,voicePacket);
                        continue;
                    }
                    if (stream.Length > Limit || (host && stream.Length > 192)) { peer.closing = true; break; }
                    var bytes = new byte[stream.Length];
                    stream.ReadBytes(bytes.AsSpan());
                    try
                    {
                        using var reader = new BinaryReader(new MemoryStream(bytes, false));
                        Received(peer, reader);
                    }
                    catch (Exception e) when (e is IOException || e is ArgumentException || e is IndexOutOfRangeException || e is FormatException)
                    {
                        peer.closing = true;
                    }
                }
                while (!peer.closing && peer.queue.Count > 0)
                {
                    var bytes = peer.queue.Peek();
                    if (driver.BeginSend(channel, peer.connection, out var writer, bytes.Length) != 0) break;
                    if (!writer.WriteBytes(bytes.AsSpan())) { driver.AbortSend(writer); peer.closing = true; break; }
                    if (driver.EndSend(writer) < 0) break;
                    peer.queue.Dequeue();
                }
                if (!peer.closing) continue;
                driver.Disconnect(peer.connection);
                links.RemoveAt(i);
                Left(peer);
            }
        }

        public void Dispose()
        {
            if (!driver.IsCreated) return;
            foreach (var link in links) driver.Disconnect(link.connection);
            driver.ScheduleUpdate().Complete();
            driver.Dispose();
        }
    }

    internal static class PartyData
    {
        public static void Point(this BinaryWriter w, Vector3 p) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
        public static Vector3 Point(this BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        public static float Number(this BinaryReader r)
        {
            float value = r.ReadSingle();
            if (!float.IsFinite(value)) throw new InvalidDataException();
            return value;
        }
    }
}
