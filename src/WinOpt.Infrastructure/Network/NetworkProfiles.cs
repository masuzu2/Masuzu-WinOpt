namespace WinOpt.Infrastructure.Network;

/// <summary>
/// Pre-curated bundles of network tweaks. The user picks a profile and the Network page applies the
/// listed (tweak → option index) pairs to the selected adapter (or all adapters, for global / per-interface
/// items). Anything not in the profile dictionary is left untouched.
/// </summary>
public static class NetworkProfiles
{
    public static readonly IReadOnlyList<NetworkProfile> All = new[]
    {
        new NetworkProfile(
            Id: "competitive",
            Title: "Competitive Gaming",
            Subtitle: "Lowest latency. Aggressive.",
            Description: "Disables every offload + power-saver that adds packet latency. Forces immediate ACKs and disables Nagle's algorithm. Best for FPS / racing / fighting games where 1–2 ms matters.",
            Glyph: "🎯",
            Selections: new Dictionary<string, int>
            {
                // Offloads
                ["interrupt_moderation"]       = 0, // Off — wake CPU on every packet
                ["flow_control"]               = 0, // Off
                ["lso_v2_ipv4"]                = 0, // Off
                ["lso_v2_ipv6"]                = 0, // Off
                ["lso_v1_ipv4"]                = 0, // Off
                ["rsc_v4"]                     = 0, // Off — RSC bad for low-latency
                ["rsc_v6"]                     = 0,
                ["tcp_checksum_v4"]            = 3, // Hardware both
                ["tcp_checksum_v6"]            = 3,
                ["udp_checksum_v4"]            = 3,
                ["udp_checksum_v6"]            = 3,
                ["ip_checksum_v4"]             = 3,
                ["ulp_offload"]                = 0,
                ["header_data_split"]          = 0,
                // Power & Wake
                ["enable_pme"]                 = 0, // Off — no sleep
                ["pm_arp_offload"]             = 0,
                ["pm_ns_offload"]              = 0,
                ["selective_suspend"]          = 0,
                ["eee"]                        = 0,
                ["green_ethernet"]             = 0,
                ["wake_on_magic"]              = 0,
                ["wake_on_pattern"]            = 0,
                // RSS
                ["rss"]                        = 1, // On
                ["rss_profile"]                = 0, // ClosestProcessor
                ["num_rss_queues"]             = 2, // 4 queues
                ["rss_base_proc"]              = 1, // skip CPU 0
                ["rss_max_proc"]               = 2, // cap at 15
                ["max_rss_processors"]         = 1, // 4 cores
                ["vmq"]                        = 0, // Off
                ["packet_direct"]              = 1, // On
                // Buffers
                ["receive_buffers"]            = 2, // 1024
                ["transmit_buffers"]           = 2,
                ["enable_coalesce"]            = 0, // Off
                // Misc
                ["priority_vlan_tag"]          = 3, // P&V
                ["jumbo_packet"]               = 0, // 1514
                ["enable_udp_tx_scaling"]      = 1,
                // Per-interface TCP
                ["tcp_ack_frequency"]          = 0, // 1 (immediate)
                ["tcp_no_delay"]               = 1, // Nagle off
                ["tcp_delack_ticks"]           = 0, // 0
                // Global stack
                ["network_throttling_index"]   = 0, // 0xFFFFFFFF disable
                ["system_responsiveness"]      = 1, // 10
                ["non_best_effort_limit"]      = 0, // 0% QoS reservation
                ["default_ttl"]                = 0, // 64
                ["max_user_port"]              = 0, // 65534
                ["tcp_timed_wait_delay"]       = 0, // 30
                ["tcp_1323_opts"]              = 1, // window scaling only
                ["max_data_retransmissions"]   = 0, // 3 — fast failover
                ["enable_icmp_redirect"]       = 0,
                ["dns_max_cache_ttl"]          = 1,
                ["dns_max_negative_cache_ttl"] = 0,
                ["disable_task_offload"]       = 0,
                ["enable_tcp_chimney"]         = 0,
                ["network_direct_disable"]     = 0,
            }),

        new NetworkProfile(
            Id: "streaming",
            Title: "Streaming / Content Creator",
            Subtitle: "Balanced — throughput + latency.",
            Description: "Keeps Large Send Offload on (helps OBS / livestream upload) and bigger buffers (handles sustained outbound), but still disables EEE / Selective Suspend / Wake-On-LAN that hurt steady-state latency.",
            Glyph: "📹",
            Selections: new Dictionary<string, int>
            {
                ["interrupt_moderation"]       = 0,
                ["flow_control"]               = 0,
                ["lso_v2_ipv4"]                = 1, // ON for throughput
                ["lso_v2_ipv6"]                = 1,
                ["lso_v1_ipv4"]                = 0,
                ["tcp_checksum_v4"]            = 3,
                ["tcp_checksum_v6"]            = 3,
                ["udp_checksum_v4"]            = 3,
                ["udp_checksum_v6"]            = 3,
                ["ip_checksum_v4"]             = 3,
                ["enable_pme"]                 = 0,
                ["pm_arp_offload"]             = 0,
                ["pm_ns_offload"]              = 0,
                ["priority_vlan_tag"]          = 3,
                ["receive_buffers"]            = 3, // 2048 — bigger for sustained stream
                ["transmit_buffers"]           = 3,
                ["rss"]                        = 1,
                ["jumbo_packet"]               = 0,
                ["eee"]                        = 0,
                ["green_ethernet"]             = 0,
                ["ulp_offload"]                = 0,
                ["wake_on_magic"]              = 0,
                ["wake_on_pattern"]            = 0,
                ["selective_suspend"]          = 0,
                ["tcp_ack_frequency"]          = 1, // 2 — let stack coalesce ACKs
                ["tcp_no_delay"]               = 1,
                ["tcp_delack_ticks"]           = 0,
                ["network_throttling_index"]   = 0,
                ["system_responsiveness"]      = 1,
                ["network_direct_disable"]    = 0,
                ["default_ttl"]                = 0,
                ["max_user_port"]              = 0,
                ["tcp_timed_wait_delay"]       = 0,
            }),

        new NetworkProfile(
            Id: "balanced",
            Title: "Balanced",
            Subtitle: "Sane defaults, mild tweaks.",
            Description: "Disables only the clearly-bad-for-latency settings (EEE, wake-on-LAN, ULP). Leaves checksum offloads + LSO at hardware defaults. Good baseline for a mixed-use PC.",
            Glyph: "⚖",
            Selections: new Dictionary<string, int>
            {
                ["interrupt_moderation"]       = 0,
                ["flow_control"]               = 0,
                ["tcp_checksum_v4"]            = 3,
                ["tcp_checksum_v6"]            = 3,
                ["udp_checksum_v4"]            = 3,
                ["udp_checksum_v6"]            = 3,
                ["ip_checksum_v4"]             = 3,
                ["enable_pme"]                 = 0,
                ["priority_vlan_tag"]          = 3,
                ["receive_buffers"]            = 2,
                ["transmit_buffers"]           = 2,
                ["rss"]                        = 1,
                ["jumbo_packet"]               = 0,
                ["eee"]                        = 0,
                ["wake_on_magic"]              = 0,
                ["wake_on_pattern"]            = 0,
                ["selective_suspend"]          = 0,
                ["tcp_ack_frequency"]          = 1,
                ["network_throttling_index"]   = 0,
                ["system_responsiveness"]      = 1,
            }),

        new NetworkProfile(
            Id: "windows_defaults",
            Title: "Reset to Windows Defaults",
            Subtitle: "Clear every override.",
            Description: "Picks every option's \"Default\" value where one is labeled. Useful to recover from a tweak that broke connectivity. Does NOT delete the registry values — re-imports the latest snapshot from %LocalAppData%\\WinOpt\\NetworkBackups instead.",
            Glyph: "↺",
            Selections: new Dictionary<string, int>
            {
                ["flow_control"]               = 3, // Rx & Tx (default)
                ["interrupt_moderation"]       = 1, // Enabled (default for most NICs)
                ["lso_v2_ipv4"]                = 1,
                ["lso_v2_ipv6"]                = 1,
                ["tcp_checksum_v4"]            = 3,
                ["tcp_checksum_v6"]            = 3,
                ["udp_checksum_v4"]            = 3,
                ["udp_checksum_v6"]            = 3,
                ["ip_checksum_v4"]             = 3,
                ["enable_pme"]                 = 1, // On (default)
                ["pm_arp_offload"]             = 1,
                ["pm_ns_offload"]              = 1,
                ["priority_vlan_tag"]          = 3,
                ["receive_buffers"]            = 1, // 512 default
                ["transmit_buffers"]           = 1,
                ["rss"]                        = 1,
                ["jumbo_packet"]               = 0,
                ["eee"]                        = 1, // EEE on (default for modern NICs)
                ["wake_on_magic"]              = 1,
                ["wake_on_pattern"]            = 1,
                ["selective_suspend"]          = 1,
                ["tcp_ack_frequency"]          = 1, // 2 (default)
                ["tcp_no_delay"]               = 0,
                ["tcp_delack_ticks"]           = 2, // 2 (default)
                ["network_throttling_index"]   = 1, // 10 (default)
                ["system_responsiveness"]      = 2, // 20 (default)
                ["default_ttl"]                = 0,
            }),
    };

    public static NetworkProfile? FindById(string id) => All.FirstOrDefault(p => p.Id == id);
}

public sealed record NetworkProfile(
    string Id,
    string Title,
    string Subtitle,
    string Description,
    string Glyph,
    IReadOnlyDictionary<string, int> Selections);
