using System.Text.RegularExpressions;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

public static class WslLinuxKit
{
    public sealed record PackageOptions(string Upgrade = "none", bool IPv4 = false, int Retries = 3, int Timeout = 20,
        string? UbuntuMirror = null, bool Recommends = false);

    static readonly Dictionary<string, string> Packages = new()
    {
        ["base"] = "bash-completion ca-certificates curl wget git git-lfs gh openssh-client rsync unzip zip tar xz-utils zstd p7zip-full ripgrep fd-find fzf jq bat tree less file man-db procps htop tmux screen ncdu du-dust rclone make gcc g++ pkg-config build-essential python3 python3-pip python3-venv pipx neovim micro mc sudo",
        ["media"] = "ffmpeg mediainfo imagemagick exiftool sox",
        ["containers"] = "podman distrobox buildah skopeo",
        ["sync"] = "syncthing wireguard-tools rclone rsync",
    };

    public static bool IsUsername(string username) => Regex.IsMatch(username, @"^[a-z_][a-z0-9_-]{0,31}$");
    public static bool IsPackage(string name) => Regex.IsMatch(name, @"^[A-Za-z0-9][A-Za-z0-9+._:-]{0,127}$");

    public static async Task AccountAsync(WslKit.Distro distro, string username, string shell, bool administrator,
        bool defaultUser, string? password, CancellationToken cancel)
    {
        if (!IsUsername(username) || !Regex.IsMatch(shell, @"^/(?:[A-Za-z0-9._-]+/)*[A-Za-z0-9._-]+$"))
            throw new ArgumentException(Lang.T("Проверь имя пользователя и путь к оболочке Linux."));
        if (password?.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
            throw new ArgumentException(Lang.T("Пароль Linux должен занимать одну строку."));

        const string account = """
            set -eu
            username=$1
            shell_path=$2
            test -x "$shell_path"
            if getent passwd "$username" >/dev/null; then
              usermod -s "$shell_path" "$username"
            else
              useradd -m -s "$shell_path" "$username"
            fi
            if [ "$3" = 1 ]; then
              if getent group sudo >/dev/null; then
                usermod -aG sudo "$username"
              elif getent group wheel >/dev/null; then
                usermod -aG wheel "$username"
              else
                echo "This distribution has no sudo or wheel group." >&2
                exit 2
              fi
            fi
            """;
        await WslKit.LinuxScriptAsync(distro, account, cancel, "root", new[] { username, shell, administrator ? "1" : "0" });
        if (!string.IsNullOrEmpty(password))
            await WslKit.LinuxInputAsync(distro, new[] { "chpasswd" }, $"{username}:{password}\n", cancel);
        if (!defaultUser) return;

        // Keep the default user in the disk, so export and import reproduce it.
        const string setDefault = """
            set -eu
            conf=/etc/wsl.conf
            tmp=$(mktemp /etc/.audion-wsl.XXXXXX)
            trap 'rm -f -- "$tmp"' EXIT
            if [ -f "$conf" ]; then
              cp -p -- "$conf" "$conf.bak.$(date +%Y%m%d-%H%M%S)-${tmp##*.}"
              awk -v user="$1" '
                /^[[:space:]]*\[[^]]+\]/ {
                  in_user=(tolower($0) ~ /^[[:space:]]*\[user\][[:space:]]*([#;].*)?$/)
                  print
                  if (in_user && !found++) print "default=" user
                  next
                }
                in_user && tolower($0) ~ /^[[:space:]]*default[[:space:]]*=/ { next }
                { print }
                END { if (!found) printf "\n[user]\ndefault=%s\n", user }
              ' "$conf" > "$tmp"
              chmod --reference="$conf" "$tmp"
              chown --reference="$conf" "$tmp"
            else
              printf '[user]\ndefault=%s\n' "$1" > "$tmp"
              chmod 0644 "$tmp"
            fi
            mv -f -- "$tmp" "$conf"
            """;
        await WslKit.LinuxScriptAsync(distro, setDefault, cancel, "root", new[] { username });
        await WslKit.RunAsync(cancel, "--terminate", distro.Name);
    }

    public static Task PackagesAsync(WslKit.Distro distro, string set, string? extra, PackageOptions options, CancellationToken cancel)
    {
        if (options.Upgrade is not ("none" or "upgrade" or "full-upgrade") || options.Retries is < 0 or > 20 || options.Timeout is < 1 or > 300)
            throw new ArgumentException(Lang.T("Проверь режим обновления, число повторов и тайм-аут."));
        var core = set.Length == 0 ? "" : Packages.TryGetValue(set, out var selected) ? selected
            : throw new ArgumentException(Lang.T("Набор пакетов не найден."), nameof(set));
        var custom = (extra ?? "").Split(new[] { ' ', '\t', '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (custom.Any(name => !IsPackage(name))) throw new ArgumentException(Lang.T("Проверь имена пакетов Linux."));
        var mirror = options.UbuntuMirror?.Trim().TrimEnd('/') ?? "";
        if (mirror.Length != 0 && (!Uri.TryCreate(mirror, UriKind.Absolute, out var address) ||
            address.Scheme is not ("http" or "https") || address.UserInfo.Length > 0 ||
            address.Query.Length > 0 || address.Fragment.Length > 0 || !Regex.IsMatch(mirror, @"^https?://[A-Za-z0-9.:/_-]+$")))
            throw new ArgumentException(Lang.T("Укажи адрес зеркала APT без логина и параметров."));

        var args = new[]
        {
            options.Upgrade, options.IPv4 ? "1" : "0", options.Retries.ToString(System.Globalization.CultureInfo.InvariantCulture),
            options.Timeout.ToString(System.Globalization.CultureInfo.InvariantCulture), mirror, options.Recommends ? "1" : "0",
            core, string.Join(' ', custom),
        };
        var script = File.ReadAllText(Path.Combine(Paths.Presets, "WSL", "audion-packages.sh"));
        return WslKit.LinuxScriptAsync(distro, script, cancel, "root", args);
    }
}
