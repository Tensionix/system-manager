#!/usr/bin/env bash
set -euo pipefail

upgrade=$1
ipv4=$2
retries=$3
timeout=$4
mirror=$5
recommends=$6
read -r -a standard <<< "$7"
read -r -a extra <<< "$8"

if command -v apt-get >/dev/null; then
  export DEBIAN_FRONTEND=noninteractive
  apt_args=(-o "Acquire::Retries=$retries" -o "Acquire::http::Timeout=$timeout" -o "Acquire::https::Timeout=$timeout")
  if [ "$ipv4" = 1 ]; then apt_args+=(-o Acquire::ForceIPv4=true); fi
  if [ -n "$mirror" ]; then
    . /etc/os-release
    if [ "$ID" != ubuntu ]; then
      echo "Ubuntu mirror selection applies only to Ubuntu." >&2
      exit 2
    fi
    shopt -s nullglob
    stamp=$(date +%Y%m%d-%H%M%S)
    for source in /etc/apt/sources.list /etc/apt/sources.list.d/*.list /etc/apt/sources.list.d/*.sources; do
      [ -f "$source" ] || continue
      if grep -Eq 'https?://(([A-Za-z0-9-]+\.)?archive\.ubuntu\.com/ubuntu|ports\.ubuntu\.com/ubuntu-ports)(/|[[:space:]]|$)' "$source"; then
        cp -p -- "$source" "$source.bak.$stamp"
        sed -Ei "s#https?://(([A-Za-z0-9-]+\.)?archive\.ubuntu\.com/ubuntu|ports\.ubuntu\.com/ubuntu-ports)/?#$mirror/#g" "$source"
      fi
    done
  fi
  apt-get "${apt_args[@]}" -o APT::Update::Error-Mode=any update
  if [ "$upgrade" != none ]; then apt-get "${apt_args[@]}" "$upgrade" -y; fi
  packages=()
  for package in "${standard[@]}"; do
    if apt-cache show -- "$package" >/dev/null 2>&1; then
      packages+=("$package")
    else
      printf 'Unavailable in APT: %s\n' "$package"
    fi
  done
  packages+=("${extra[@]}")
  if [ "${#packages[@]}" -gt 0 ]; then
    if [ "$recommends" = 0 ]; then apt_args+=(--no-install-recommends); fi
    apt-get "${apt_args[@]}" install -y -- "${packages[@]}"
  fi
elif command -v dnf >/dev/null; then
  if [ -n "$mirror" ]; then echo "APT mirror selection applies only to Ubuntu." >&2; exit 2; fi
  dnf makecache -y
  case "$upgrade" in
    upgrade) dnf upgrade -y ;;
    full-upgrade) dnf distro-sync -y ;;
  esac
  packages=()
  for package in "${standard[@]}"; do
    case "$package" in
      build-essential) continue ;;
      g++) package=gcc-c++ ;;
      pkg-config) package=pkgconf-pkg-config ;;
      exiftool) package=perl-Image-ExifTool ;;
    esac
    if dnf -q list "$package" >/dev/null 2>&1; then
      packages+=("$package")
    else
      printf 'Unavailable in DNF: %s\n' "$package"
    fi
  done
  packages+=("${extra[@]}")
  if [ "${#packages[@]}" -gt 0 ]; then dnf --setopt="install_weak_deps=$recommends" install -y "${packages[@]}"; fi
elif command -v zypper >/dev/null; then
  if [ -n "$mirror" ]; then echo "APT mirror selection applies only to Ubuntu." >&2; exit 2; fi
  zypper --non-interactive refresh
  case "$upgrade" in
    upgrade) zypper --non-interactive update ;;
    full-upgrade) zypper --non-interactive dup ;;
  esac
  packages=()
  for package in "${standard[@]}"; do
    if zypper --non-interactive search -x "$package" >/dev/null 2>&1; then packages+=("$package"); fi
  done
  packages+=("${extra[@]}")
  if [ "${#packages[@]}" -gt 0 ]; then
    zy_args=(--non-interactive install)
    if [ "$recommends" = 0 ]; then zy_args+=(--no-recommends); fi
    zypper "${zy_args[@]}" "${packages[@]}"
  fi
else
  echo "This operation needs apt-get, dnf or zypper." >&2
  exit 2
fi
