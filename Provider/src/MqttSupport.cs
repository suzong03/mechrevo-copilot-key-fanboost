using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace CopilotFanBoost
{    internal sealed class MqttPacket
    {
        public int Type;
        public int Flags;
        public byte[] Body;
    }

    internal static class MqttUtil
    {
        public static void SendConnect(NetworkStream stream, string clientId, string userName, string password)
        {
            byte[] body = Combine(
                EncodeString("MQTT"),
                new byte[] { 0x04, 0xC2, 0x00, 0x3C },
                EncodeString(clientId),
                EncodeString(userName),
                EncodeString(password));
            WritePacket(stream, 0x10, body);
        }

        public static void SendSubscribe(NetworkStream stream, int packetId, string topic, byte qos)
        {
            byte[] body = Combine(
                new byte[] { (byte)(packetId >> 8), (byte)(packetId & 0xFF) },
                EncodeString(topic),
                new byte[] { qos });
            WritePacket(stream, 0x82, body);
        }

        public static void SendPublish(NetworkStream stream, string topic, string payload, int qos, int packetId)
        {
            byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
            byte[] body;
            if (qos == 0)
            {
                body = Combine(EncodeString(topic), payloadBytes);
            }
            else
            {
                body = Combine(
                    EncodeString(topic),
                    new byte[] { (byte)(packetId >> 8), (byte)(packetId & 0xFF) },
                    payloadBytes);
            }
            WritePacket(stream, (byte)(0x30 | (qos << 1)), body);
        }

        public static void SendPing(NetworkStream stream)
        {
            WritePacket(stream, 0xC0, new byte[0]);
        }

        public static MqttPacket ReadPacket(NetworkStream stream)
        {
            int first = stream.ReadByte();
            if (first < 0)
            {
                throw new IOException("Connection closed");
            }

            MqttPacket packet = new MqttPacket();
            packet.Type = first >> 4;
            packet.Flags = first & 0x0F;

            int multiplier = 1;
            int length = 0;
            int byteValue;
            int guard = 0;
            do
            {
                byteValue = stream.ReadByte();
                if (byteValue < 0)
                {
                    throw new IOException("Connection closed");
                }
                length += (byteValue & 0x7F) * multiplier;
                multiplier *= 128;
                guard++;
            }
            while ((byteValue & 0x80) != 0 && guard < 5);

            packet.Body = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int read = stream.Read(packet.Body, offset, length - offset);
                if (read <= 0)
                {
                    throw new IOException("Connection closed");
                }
                offset += read;
            }
            return packet;
        }

        private static void WritePacket(NetworkStream stream, byte header, byte[] body)
        {
            byte[] length = EncodeRemainingLength(body.Length);
            stream.WriteByte(header);
            stream.Write(length, 0, length.Length);
            if (body.Length > 0)
            {
                stream.Write(body, 0, body.Length);
            }
            stream.Flush();
        }

        private static byte[] EncodeString(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            return Combine(new byte[] { (byte)(bytes.Length >> 8), (byte)(bytes.Length & 0xFF) }, bytes);
        }

        private static byte[] EncodeRemainingLength(int length)
        {
            List<byte> bytes = new List<byte>();
            int value = length;
            do
            {
                int digit = value % 128;
                value = value / 128;
                if (value > 0)
                {
                    digit = digit | 0x80;
                }
                bytes.Add((byte)digit);
            }
            while (value > 0);
            return bytes.ToArray();
        }

        private static byte[] Combine(params byte[][] arrays)
        {
            int total = 0;
            for (int i = 0; i < arrays.Length; i++)
            {
                total += arrays[i].Length;
            }
            byte[] result = new byte[total];
            int offset = 0;
            for (int i = 0; i < arrays.Length; i++)
            {
                Buffer.BlockCopy(arrays[i], 0, result, offset, arrays[i].Length);
                offset += arrays[i].Length;
            }
            return result;
        }
    }

    internal sealed class GcuOneShot
    {
        private const string ClientId = "UWPClient_9";
        private const string UserName = "UWPClient_User_9";
        private const string Password = "UWPClient_Pwd888881772688_9";

        public static void SendFanAction(string action)
        {
            using (TcpClient client = new TcpClient())
            {
                client.NoDelay = true;
                client.Connect("127.0.0.1", 13688);
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 3000;
                    stream.WriteTimeout = 3000;
                    MqttUtil.SendConnect(stream, ClientId, UserName, Password);
                    MqttPacket ack = MqttUtil.ReadPacket(stream);
                    if (ack.Type != 2 || ack.Body.Length < 2 || ack.Body[1] != 0)
                    {
                        throw new IOException("MQTT connect was rejected");
                    }

                    MqttUtil.SendPublish(stream, "Fan/Control", "{\"Action\":\"" + action + "\"}", 1, 1);
                    try
                    {
                        for (int i = 0; i < 20; i++)
                        {
                            MqttPacket packet = MqttUtil.ReadPacket(stream);
                            if (packet.Type == 4)
                            {
                                break;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }

        public static string ToggleFanBoost()
        {
            using (TcpClient client = new TcpClient())
            {
                client.NoDelay = true;
                client.Connect("127.0.0.1", 13688);
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 3000;
                    stream.WriteTimeout = 3000;
                    MqttUtil.SendConnect(stream, ClientId, UserName, Password);
                    MqttPacket ack = MqttUtil.ReadPacket(stream);
                    if (ack.Type != 2 || ack.Body.Length < 2 || ack.Body[1] != 0)
                    {
                        throw new IOException("MQTT connect was rejected");
                    }

                    int packetId = 1;
                    MqttUtil.SendSubscribe(stream, packetId++, "Fan/Status", 0);
                    bool subscribed = false;
                    bool stateKnown = false;
                    bool stateOn = false;
                    DateTime subscribeDeadline = DateTime.Now.AddSeconds(5);
                    while (!subscribed && DateTime.Now < subscribeDeadline)
                    {
                        MqttPacket packet = MqttUtil.ReadPacket(stream);
                        if (packet.Type == 9)
                        {
                            subscribed = true;
                        }
                        else if (packet.Type == 3)
                        {
                            bool parsedOn;
                            if (TryParseFanStatus(packet, out parsedOn))
                            {
                                stateOn = parsedOn;
                                stateKnown = true;
                            }
                        }
                    }
                    if (!subscribed)
                    {
                        throw new IOException("MQTT SUBACK timeout");
                    }

                    MqttUtil.SendPublish(stream, "Setting/Control", "{\"Action\":\"COPILOTKEY_UNLOCK\"}", 1, packetId++);
                    MqttUtil.SendPublish(stream, "Fan/Control", "{\"Action\":\"GETSTATUS\"}", 1, packetId++);

                    DateTime stateDeadline = DateTime.Now.AddSeconds(5);
                    while (!stateKnown && DateTime.Now < stateDeadline)
                    {
                        MqttPacket packet = MqttUtil.ReadPacket(stream);
                        if (packet.Type == 3)
                        {
                            bool parsedOn;
                            if (TryParseFanStatus(packet, out parsedOn))
                            {
                                stateOn = parsedOn;
                                stateKnown = true;
                            }
                        }
                    }
                    if (!stateKnown)
                    {
                        throw new IOException("Fan/Status timeout");
                    }

                    string action = stateOn ? "FAN_BOOST_OFF" : "FAN_BOOST_ON";
                    MqttUtil.SendPublish(stream, "Fan/Control", "{\"Action\":\"" + action + "\"}", 1, packetId++);
                    try
                    {
                        stream.ReadTimeout = 1000;
                        for (int i = 0; i < 20; i++)
                        {
                            MqttPacket packet = MqttUtil.ReadPacket(stream);
                            if (packet.Type == 4)
                            {
                                break;
                            }
                        }
                    }
                    catch
                    {
                    }
                    return action;
                }
            }
        }

        private static bool TryParseFanStatus(MqttPacket packet, out bool on)
        {
            on = false;
            if (packet.Body.Length < 2)
            {
                return false;
            }
            int topicLength = (packet.Body[0] << 8) | packet.Body[1];
            if (packet.Body.Length < 2 + topicLength)
            {
                return false;
            }
            string topic = Encoding.UTF8.GetString(packet.Body, 2, topicLength);
            int qos = (packet.Flags >> 1) & 3;
            int offset = 2 + topicLength + (qos > 0 ? 2 : 0);
            if (offset > packet.Body.Length || topic != "Fan/Status")
            {
                return false;
            }
            string payload = Encoding.UTF8.GetString(packet.Body, offset, packet.Body.Length - offset);
            Match match = Regex.Match(payload, "\"FanBoostEnable\"\\s*:\\s*\"?([01])\"?");
            if (!match.Success)
            {
                return false;
            }
            on = match.Groups[1].Value == "1";
            return true;
        }
    }
}

