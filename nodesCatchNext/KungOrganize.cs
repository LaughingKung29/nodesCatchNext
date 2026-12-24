using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using nodesCatchNext.Mode;

namespace nodesCatchNext;

/// <summary>
/// Kung 定制版整理核心：实质指纹去重、出口探测、按出口重命名、固定排序、结果分类、整理报告。
/// 纯逻辑与网络探测分离，命名/去重/排序/分类可独立单元测试。
/// </summary>
internal static class KungOrganize
{
	public class ExitResult
	{
		public bool Ok;
		public string Ip = "";
		public string Country = "";
		public string CountryCode = "";
		public string Provider = "";
		public string Asn = "";
		public string Source = "";
		public string Error = "";
	}

	// ---------- 实质指纹与去重 ----------

	public static string Fingerprint(VmessItem n)
	{
		if (n == null) return "";
		string[] parts =
		{
			n.configType.ToString(CultureInfo.InvariantCulture),
			(n.address ?? "").Trim().ToLowerInvariant(),
			n.port.ToString(CultureInfo.InvariantCulture),
			n.id ?? "",
			n.alterId.ToString(CultureInfo.InvariantCulture),
			(n.security ?? "").Trim().ToLowerInvariant(),
			(n.network ?? "").Trim().ToLowerInvariant(),
			(n.headerType ?? "").Trim().ToLowerInvariant(),
			(n.requestHost ?? "").Trim().ToLowerInvariant(),
			n.path ?? "",
			(n.streamSecurity ?? "").Trim().ToLowerInvariant(),
			(n.allowInsecure ?? "").Trim().ToLowerInvariant(),
			(n.flow ?? "").Trim().ToLowerInvariant(),
			n.plugin ?? "",
			(n.sni ?? "").Trim().ToLowerInvariant(),
			n.publicKey ?? "",
			n.shortId ?? "",
			(n.fingerprint ?? "").Trim().ToLowerInvariant()
		};
		using (SHA256 sha = SHA256.Create())
		{
			byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\u001f", parts)));
			return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
		}
	}

	/// <summary>返回重复分组（每组为下标列表，仅含数量大于 1 的组）。</summary>
	public static List<List<int>> DuplicateGroups(IList<VmessItem> nodes)
	{
		Dictionary<string, List<int>> map = new Dictionary<string, List<int>>();
		for (int i = 0; i < nodes.Count; i++)
		{
			string fp = Fingerprint(nodes[i]);
			nodes[i].kungFingerprint = fp;
			if (!map.TryGetValue(fp, out List<int> list))
			{
				list = new List<int>();
				map[fp] = list;
			}
			list.Add(i);
		}
		return map.Values.Where(g => g.Count > 1).ToList();
	}

	/// <summary>去重保留每组第一个，⚡/锁定/原名信息并入保留项。</summary>
	public static List<VmessItem> Dedup(IList<VmessItem> nodes, out int removed)
	{
		List<VmessItem> result = new List<VmessItem>();
		Dictionary<string, VmessItem> seen = new Dictionary<string, VmessItem>();
		removed = 0;
		foreach (VmessItem n in nodes)
		{
			EnsureOriginalName(n);
			string fp = Fingerprint(n);
			n.kungFingerprint = fp;
			if (seen.TryGetValue(fp, out VmessItem keep))
			{
				keep.starred = keep.starred || n.starred || (n.remarks ?? "").Contains("⚡");
				keep.nameLocked = keep.nameLocked || n.nameLocked;
				removed++;
			}
			else
			{
				seen[fp] = n;
				result.Add(n);
			}
		}
		return result;
	}

	public static void EnsureOriginalName(VmessItem n)
	{
		if (n == null) return;
		if (string.IsNullOrEmpty(n.originalName))
			n.originalName = n.remarks ?? "";
		if ((n.remarks ?? "").Contains("⚡"))
			n.starred = true;
	}

	// ---------- 国家与服务商清洗 ----------

	private static readonly Dictionary<string, string> CountryByCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		{ "HK", "香港" }, { "TW", "台湾" }, { "JP", "日本" }, { "SG", "新加坡" },
		{ "KR", "韩国" }, { "US", "美国" }, { "CN", "中国" }, { "MO", "澳门" },
		{ "GB", "英国" }, { "DE", "德国" }, { "FR", "法国" }, { "NL", "荷兰" },
		{ "CA", "加拿大" }, { "AU", "澳大利亚" }, { "TH", "泰国" }, { "MY", "马来西亚" },
		{ "PH", "菲律宾" }, { "VN", "越南" }, { "ID", "印度尼西亚" }, { "IN", "印度" },
		{ "RU", "俄罗斯" }, { "TR", "土耳其" }, { "ES", "西班牙" }, { "IT", "意大利" },
		{ "CH", "瑞士" }, { "SE", "瑞典" }, { "NO", "挪威" }, { "FI", "芬兰" },
		{ "DK", "丹麦" }, { "PL", "波兰" }, { "CZ", "捷克" }, { "AT", "奥地利" },
		{ "BE", "比利时" }, { "IE", "爱尔兰" }, { "PT", "葡萄牙" }, { "GR", "希腊" },
		{ "RO", "罗马尼亚" }, { "BG", "保加利亚" }, { "HU", "匈牙利" }, { "UA", "乌克兰" },
		{ "BR", "巴西" }, { "MX", "墨西哥" }, { "AR", "阿根廷" }, { "CL", "智利" },
		{ "ZA", "南非" }, { "AE", "阿联酋" }, { "IL", "以色列" }, { "NZ", "新西兰" },
		{ "LU", "卢森堡" }, { "IS", "冰岛" }, { "EE", "爱沙尼亚" }, { "LV", "拉脱维亚" },
		{ "LT", "立陶宛" }, { "SK", "斯洛伐克" }, { "SI", "斯洛文尼亚" }, { "HR", "克罗地亚" },
		{ "RS", "塞尔维亚" }, { "KZ", "哈萨克斯坦" }, { "UZ", "乌兹别克斯坦" }, { "PK", "巴基斯坦" },
		{ "BD", "孟加拉国" }, { "LK", "斯里兰卡" }, { "NP", "尼泊尔" }, { "MM", "缅甸" },
		{ "KH", "柬埔寨" }, { "LA", "老挝" }, { "BN", "文莱" }, { "MN", "蒙古" }
	};

	public static string CountryChinese(string code, string englishName)
	{
		if (!string.IsNullOrEmpty(code) && CountryByCode.TryGetValue(code.Trim(), out string cn))
			return cn;
		if (!string.IsNullOrEmpty(englishName))
		{
			// 已是中文则直接用
			if (Regex.IsMatch(englishName, "[\u4e00-\u9fff]"))
				return englishName.Trim();
			foreach (KeyValuePair<string, string> kv in CountryByCode)
			{
				// 英文名无法可靠反查时保留原文，预览里可手改
				_ = kv;
				break;
			}
			return englishName.Trim();
		}
		return "";
	}

	private static readonly string[] ProviderSuffixes =
	{
		"Inc.", "Inc", "Ltd.", "Ltd", "LLC", "L.L.C.", "Corp.", "Corp", "Corporation",
		"Company", "Co.", "Limited", "GmbH", "B.V.", "BV", "S.A.", "Pte.", "Pte"
		// 注意：Communications/Network/Systems 等是服务商名称的一部分（如 GTTCommunications），不删除
	};

	public static string CleanProvider(string raw, IDictionary<string, string> aliases)
	{
		if (string.IsNullOrWhiteSpace(raw))
			return "未知服务商";
		string s = raw.Trim();
		if (aliases != null && aliases.TryGetValue(s, out string alias) && !string.IsNullOrEmpty(alias))
			return alias;
		// 去括号内容，如 (Beijing)
		s = Regex.Replace(s, @"\([^)]*\)", " ");
		// 去 AS 编号前缀
		s = Regex.Replace(s, @"^AS\d+\s+", "", RegexOptions.IgnoreCase);
		foreach (string suffix in ProviderSuffixes)
		{
			s = Regex.Replace(s, @"[\s,]+" + Regex.Escape(suffix) + @"\.?$", "", RegexOptions.IgnoreCase);
		}
		// 知名品牌归一（真机反馈：Amazon.com, Inc. / Amazon Data Services HongKong 应为 Amazon）
		string lower = s.ToLowerInvariant();
		if (lower.StartsWith("amazon")) return "Amazon";
		if (lower.StartsWith("google")) return "Google";
		if (lower.StartsWith("microsoft")) return "Microsoft";
		if (lower.StartsWith("cloudflare")) return "Cloudflare";
		if (lower.StartsWith("alibaba") || lower.StartsWith("aliyun")) return "阿里云";
		if (lower.StartsWith("tencent")) return "腾讯云";
		if (lower.StartsWith("oracle")) return "Oracle";
		if (lower.StartsWith("vultr") || lower.StartsWith("constant company")) return "Vultr";
		if (lower.StartsWith("digitalocean")) return "DigitalOcean";
		if (lower.StartsWith("hetzner")) return "Hetzner";
		if (lower.StartsWith("contabo")) return "Contabo";
		if (lower.StartsWith("ovh")) return "OVH";
		if (lower.StartsWith("akamai") || lower.StartsWith("linode")) return "Akamai";
		// 去域名后缀，如 FDCservers.net -> FDCservers
		s = Regex.Replace(s, @"\.(com|net|org|io|co|xyz|info|biz)$", "", RegexOptions.IgnoreCase);
		// 只保留中文、字母、数字
		s = Regex.Replace(s, @"[^\u4e00-\u9fffA-Za-z0-9]", "");
		if (s.Length == 0)
			return "未知服务商";
		if (aliases != null && aliases.TryGetValue(s, out string alias2) && !string.IsNullOrEmpty(alias2))
			return alias2;
		return s;
	}

	// ---------- 重命名 ----------

	private static string OriginalProtocolMarker(VmessItem n)
	{
		string name = n.originalName ?? n.remarks ?? "";
		// 只保留原名已有的标记；Hy2 尾巴按定版规则删除，不保留
		if (Regex.IsMatch(name, @"(?i)(^|[-_\s])SSR($|[-_\s0-9])")) return "-SSR";
		if (Regex.IsMatch(name, @"(?i)(^|[-_\s])WSS($|[-_\s0-9])")) return "-WSS";
		if (Regex.IsMatch(name, @"(?i)(^|[-_\s])SS($|[-_\s0-9])")) return "-SS";
		if (Regex.IsMatch(name, @"(?i)AnyTLS")) return "-AnyTLS";
		if (Regex.IsMatch(name, @"(?i)(^|[-_\s])TUIC($|[-_\s0-9])")) return "-TUIC";
		return "";
	}

	/// <summary>
	/// 为一批节点生成拟新名并写入 proposedName。
	/// 锁定、未知出口、出口非实测的节点不生成（proposedName 置空）。
	/// 同名组全部编号，序号紧贴尾部。
	/// </summary>
	public static int BuildProposedNames(IList<VmessItem> nodes, IDictionary<string, string> aliases)
	{
		Dictionary<string, List<VmessItem>> groups = new Dictionary<string, List<VmessItem>>();
		int built = 0;
		foreach (VmessItem n in nodes)
		{
			EnsureOriginalName(n);
			n.proposedName = "";
			if (n.nameLocked)
				continue;
			if (string.IsNullOrEmpty(n.exitCountry) || n.exitStatus != "实测")
				continue;
			string provider = CleanProvider(n.exitProvider, aliases);
			string sep = n.starred ? "⚡" : "-";
			string baseName = n.exitCountry + sep + provider + OriginalProtocolMarker(n);
			if (!groups.TryGetValue(baseName, out List<VmessItem> list))
			{
				list = new List<VmessItem>();
				groups[baseName] = list;
			}
			list.Add(n);
		}
		foreach (KeyValuePair<string, List<VmessItem>> kv in groups)
		{
			if (kv.Value.Count == 1)
			{
				kv.Value[0].proposedName = kv.Key;
				built++;
			}
			else
			{
				for (int i = 0; i < kv.Value.Count; i++)
				{
					kv.Value[i].proposedName = kv.Key + (i + 1).ToString(CultureInfo.InvariantCulture);
					built++;
				}
			}
		}
		return built;
	}

	// ---------- 固定排序 ----------

	private static readonly string[] RegionOrder = { "香港", "台湾", "日本", "新加坡", "韩国", "美国" };

	/// <summary>从名字猜地区（仅排序用，不改名）：认中文地区名任意位置、国旗和 HK/JP 等代码前缀。</summary>
	public static string CountryFromName(VmessItem n)
	{
		string name = (n.remarks ?? "") + " " + (n.originalName ?? "");
		string[] known = { "香港", "台湾", "日本", "新加坡", "韩国", "美国", "德国", "英国", "法国", "荷兰", "加拿大", "澳大利亚", "印度", "泰国", "马来西亚", "菲律宾", "越南", "俄罗斯", "土耳其", "巴西", "阿联酋" };
		foreach (string r in known)
		{
			if (name.Contains(r))
				return r;
		}
		string upper = name.ToUpperInvariant();
		if (Regex.IsMatch(upper, @"(^|[^A-Z])HK([^A-Z]|$)")) return "香港";
		if (Regex.IsMatch(upper, @"(^|[^A-Z])TW([^A-Z]|$)")) return "台湾";
		if (Regex.IsMatch(upper, @"(^|[^A-Z])JP([^A-Z]|$)")) return "日本";
		if (Regex.IsMatch(upper, @"(^|[^A-Z])SG([^A-Z]|$)")) return "新加坡";
		if (Regex.IsMatch(upper, @"(^|[^A-Z])KR([^A-Z]|$)")) return "韩国";
		if (Regex.IsMatch(upper, @"(^|[^A-Z])US([^A-Z]|$)")) return "美国";
		if (Regex.IsMatch(upper, @"(^|[^A-Z])DE([^A-Z]|$)")) return "德国";
		if (Regex.IsMatch(upper, @"(^|[^A-Z])GB([^A-Z]|$)")) return "英国";
		return "";
	}

	public static int RegionRank(VmessItem n)
	{
		string country = !string.IsNullOrEmpty(n.exitCountry) ? n.exitCountry : CountryFromName(n);
		if (string.IsNullOrEmpty(country))
			return 100; // 未知地区最后
		int idx = Array.IndexOf(RegionOrder, country);
		return idx >= 0 ? idx : 50;
	}

	public static List<VmessItem> SortKung(IList<VmessItem> nodes)
	{
		return nodes
			.OrderBy(RegionRank)
			.ThenBy(n => !string.IsNullOrEmpty(n.exitCountry) ? n.exitCountry : CountryFromName(n), StringComparer.Ordinal)
			.ThenBy(n => n.remarks ?? "", StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	// ---------- 结果分类 ----------

	public static double? ParseDelayMs(string s)
	{
		if (string.IsNullOrEmpty(s)) return null;
		Match m = Regex.Match(s, @"([0-9]+(?:\.[0-9]+)?)\s*ms", RegexOptions.IgnoreCase);
		if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double v))
			return v;
		return null;
	}

	public static double? ParseSpeedMbps(string s)
	{
		if (string.IsNullOrEmpty(s)) return null;
		Match m = Regex.Match(s, @"([0-9]+(?:\.[0-9]+)?)\s*(MB/s|KB/s|Mbps)", RegexOptions.IgnoreCase);
		if (!m.Success) return null;
		if (!double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double v))
			return null;
		string unit = m.Groups[2].Value.ToUpperInvariant();
		if (unit == "KB/S") return v / 1024.0;
		if (unit == "MBPS") return v / 8.0;
		return v;
	}

	private static bool IsPending(string s)
	{
		return string.IsNullOrEmpty(s) || s.Contains("等待") || s.Contains("正在") || s.Contains("取消");
	}

	/// <summary>按需求 §8.2 分类。延迟失败但下载/出口成功不判全失败。</summary>
	public static string Classify(VmessItem n, double lowSpeedMbps)
	{
		bool exitOk = n.exitStatus == "实测" && !string.IsNullOrEmpty(n.exitCountry);
		bool exitTested = !string.IsNullOrEmpty(n.exitStatus);
		double? delay = ParseDelayMs(n.httpsDelay);
		double? speed = ParseSpeedMbps(n.testResult);
		bool delayTested = !IsPending(n.httpsDelay);
		bool speedTested = !IsPending(n.testResult);

		if (!exitTested && !delayTested && !speedTested)
			return "未测试";
		if (exitOk && delay.HasValue && speed.HasValue)
			return speed.Value < lowSpeedMbps ? "低速" : "正常";
		if (!delay.HasValue && delayTested && (exitOk || speed.HasValue))
			return "延迟异常";
		if (exitTested && !exitOk && (delay.HasValue || speed.HasValue))
			return "出口异常";
		if (speed.HasValue && speed.Value < lowSpeedMbps)
			return "低速";
		if (exitOk || delay.HasValue || speed.HasValue)
			return "正常";
		if (exitTested && delayTested && speedTested)
			return "全失败";
		return "未测试";
	}

	// ---------- 出口探测 ----------

	public static string ParseTraceIp(string trace)
	{
		if (string.IsNullOrEmpty(trace)) return "";
		foreach (string line in trace.Split('\n'))
		{
			string t = line.Trim();
			if (t.StartsWith("ip=", StringComparison.OrdinalIgnoreCase))
				return t.Substring(3).Trim();
		}
		return "";
	}

	public static ExitResult ParseLookupJson(string json, string ip, string source)
	{
		ExitResult r = new ExitResult { Ip = ip, Source = source };
		try
		{
			JObject o = JObject.Parse(json);
			string code = (string)(o["countryCode"] ?? o["country_code"] ?? o["countrycode"]);
			string country = (string)(o["country"] ?? o["country_name"]);
			// ip-api 的 country 是英文名、countryCode 是代码；net.coffee 两者都有
			r.CountryCode = code ?? "";
			r.Country = CountryChinese(code, country);
			r.Provider = (string)(o["company_name"] ?? o["asOrganization"] ?? o["org"] ?? o["isp"] ?? o["as"]) ?? "";
			object asn = o["asn"] ?? o["as"];
			r.Asn = asn == null ? "" : asn.ToString();
			r.Ok = !string.IsNullOrEmpty(r.Country);
			if (!r.Ok) r.Error = "出口查询无国家字段";
		}
		catch (Exception ex)
		{
			r.Error = "出口响应解析失败: " + ex.Message;
		}
		return r;
	}

	private static string HttpGet(string url, int timeoutMs, WebProxy proxy)
	{
		HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
		req.Method = "GET";
		req.Timeout = timeoutMs;
		req.ReadWriteTimeout = timeoutMs;
		req.Proxy = proxy; // null 表示直连，不走系统代理
		req.UserAgent = "nodesCatchNext-Kung/1.0";
		using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
		using (Stream stream = resp.GetResponseStream())
		using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
		{
			return reader.ReadToEnd();
		}
	}

	/// <summary>
	/// 经本地 Mihomo 入站端口（每节点一个 listener）探测真实出口：
	/// 先经节点访问 ip.net.coffee/cdn-cgi/trace 拿出口 IP，
	/// 再直连 /api/ip/lookup/{ip} 查国家与服务商；失败时用 ip-api 备用。
	/// </summary>
	public static ExitResult ProbeExit(int proxyPort, int timeoutSeconds)
	{
		int timeoutMs = Math.Max(2, timeoutSeconds) * 1000;
		ExitResult result = new ExitResult();
		try
		{
			WebProxy proxy = new WebProxy("127.0.0.1", proxyPort);
			string ip = null;
			Exception lastError = null;
			foreach (string url in new[]
			{
				"https://ip.net.coffee/cdn-cgi/trace",
				"https://www.cloudflare.com/cdn-cgi/trace",
				"https://api.ipify.org"
			})
			{
				try
				{
					// 备用接口短超时，避免死节点被多轮探测拖慢
					int t = url.Contains("ip.net.coffee") ? timeoutMs : Math.Min(timeoutMs, 3000);
					string trace = HttpGet(url, t, proxy);
					ip = ParseTraceIp(trace);
					if (string.IsNullOrEmpty(ip) && System.Net.IPAddress.TryParse((trace ?? "").Trim(), out _))
						ip = trace.Trim();
					if (!string.IsNullOrEmpty(ip))
						break;
				}
				catch (Exception ex)
				{
					lastError = ex;
				}
			}
			if (string.IsNullOrEmpty(ip) && lastError != null)
				throw lastError;
			if (string.IsNullOrEmpty(ip))
			{
				result.Error = "trace 未返回出口 IP";
				return result;
			}
			try
			{
				string json = HttpGet("https://ip.net.coffee/api/ip/lookup/" + Uri.EscapeDataString(ip), timeoutMs, null);
				result = ParseLookupJson(json, ip, "ip.net.coffee");
				if (result.Ok) return result;
			}
			catch
			{
				// 落到备用源
			}
			string fallback = HttpGet("http://ip-api.com/json/" + Uri.EscapeDataString(ip) + "?fields=status,country,countryCode,isp,org,as", timeoutMs, null);
			result = ParseLookupJson(fallback, ip, "ip-api");
			return result;
		}
		catch (Exception ex)
		{
			result.Error = ex.Message;
			return result;
		}
	}

	public static void ApplyExitResult(VmessItem n, ExitResult r)
	{
		n.exitTestTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
		if (r != null && r.Ok)
		{
			n.exitIp = r.Ip;
			n.exitCountry = r.Country;
			n.exitCountryCode = r.CountryCode;
			n.exitProvider = r.Provider;
			n.exitAsn = r.Asn;
			n.exitSource = r.Source;
			n.exitStatus = "实测";
			n.failReason = "";
		}
		else
		{
			n.exitStatus = "失败";
			n.failReason = r == null ? "无结果" : r.Error;
		}
	}

	public static bool ExitCacheFresh(VmessItem n, int cacheDays)
	{
		if (n.exitStatus != "实测" || string.IsNullOrEmpty(n.exitCountry))
			return false;
		if (DateTime.TryParse(n.exitTestTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t))
			return (DateTime.Now - t).TotalDays <= Math.Max(0, cacheDays);
		return false;
	}

	// ---------- 整理报告 ----------

	private static string Csv(string s)
	{
		s = s ?? "";
		if (s.Contains(",") || s.Contains("\"") || s.Contains("\n"))
			return "\"" + s.Replace("\"", "\"\"") + "\"";
		return s;
	}

	public static string BuildReportCsv(IList<VmessItem> nodes, double lowSpeedMbps)
	{
		StringBuilder sb = new StringBuilder();
		sb.AppendLine("原名,新名,协议,出口国家,出口服务商,ASN,出口IP,出口状态,HTTPS延迟,平均速度,峰值速度,分类,失败原因");
		foreach (VmessItem n in nodes)
		{
			string proto = Enum.IsDefined(typeof(EConfigType), n.configType)
				? ((EConfigType)n.configType).ToString()
				: n.configType.ToString(CultureInfo.InvariantCulture);
			sb.AppendLine(string.Join(",", new[]
			{
				Csv(n.originalName), Csv(n.remarks), Csv(proto), Csv(n.exitCountry),
				Csv(n.exitProvider), Csv(n.exitAsn), Csv(n.exitIp), Csv(n.exitStatus),
				Csv(n.httpsDelay), Csv(n.testResult), Csv(n.MaxSpeed),
				Csv(Classify(n, lowSpeedMbps)), Csv(n.failReason)
			}));
		}
		return sb.ToString();
	}
}
