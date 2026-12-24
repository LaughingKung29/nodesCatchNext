using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace nodesCatchNext;

internal class Global
{
	public static readonly IEnumerable<string> ssSecuritys = new HashSet<string>
	{
		"aes-128-gcm", "aes-192-gcm", "aes-256-gcm", "aes-128-cfb", "aes-192-cfb", "aes-256-cfb", "aes-128-ctr", "aes-192-ctr", "aes-256-ctr", "rc4-md5",
		"chacha20-ietf", "xchacha20", "chacha20-ietf-poly1305", "xchacha20-ietf-poly1305", "none", "plain",
		// Shadowsocks 2022 (blake3) 加密方式
		"2022-blake3-aes-128-gcm", "2022-blake3-aes-256-gcm", "2022-blake3-chacha20-poly1305"
	};

	public static bool reloadV2ray { get; set; }

	// 定制版：动态端口，被占用时自动换空闲端口
	public static int MihomoMixedPort = 40000;
	public static int MihomoCtlPort = 40001;
	public static int SubconverterPort = 25500;
	public static int ListenerBase = 50001;
	public static string CurrentTabId;

	public static int FindFreePort(int start)
	{
		for (int port = start; port < start + 200; port++)
		{
			try
			{
				TcpListener listener = new TcpListener(IPAddress.Loopback, port);
				listener.Start();
				listener.Stop();
				return port;
			}
			catch
			{
			}
		}
		return start;
	}

	public static Job processJob { get; set; }
}
