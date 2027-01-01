#!/bin/bash
# Runs on a Linux PC with KDE and Proton: starts two isolated copies of the game (~/ror2-test) that play with each other.
# docs/DEVELOPMENT.md says how to prepare that folder.
# play.sh <mini|full|clean> [tests separated by commas]. clean: only what the zip asks for, already installed by install.py.
# LAB_SIZE=1600x900 bigger windows. LAB_SECONDS=3600 longest run. LAB_LAG="100 30 3" ms each way, jitter and % lost.
# LAB_HOSTS=2 LAB_GUESTS=2 players on each screen. LAB_CFG="[6. Magnet]\nEnabled = false\n" settings file of the guest, or of LAB_CFG_ROLE=host.
# LAB_ROLES=host starts only that copy. LAB_DLL=dll-old takes the mod and the tests from another folder.
# LAB_STAGE=golemplains2 always starts there instead of on a random stage.
# LAB_BEFORE="command" runs first, for example to wake the screen up.
set -u
root=~/ror2-test; set_name=$1; size=${LAB_SIZE:-960x540}; export LAB_TESTS=${2:-} LAB_BUS="Z:$root/bus"
# One by one: a unit that isn't there would cancel the others.
for unit in ror2-host ror2-client ror2-lag; do systemctl --user stop $unit; systemctl --user reset-failed $unit; done 2>/dev/null
rm -rf "$root/bus"; mkdir -p "$root/bus"
eval "${LAB_BEFORE:-}"
if [ -n "${LAB_LAG:-}" ]; then
  export LAB_PORT=7778
  systemd-run --user --quiet --unit=ror2-lag --collect python3 "$root/lag.py" 7778 7777 $LAB_LAG
fi
passed=(); for name in $(compgen -e LAB_); do passed+=(-E "$name=${!name}"); done

for role in ${LAB_ROLES:-host client}; do
  profile=$root/$role/$set_name
  if [ ! -d "$profile" ]; then
    mkdir -p "$profile"
    cp -r --reflink=auto "$root/pack-source/BepInEx" "$profile/"
    rm -rf "$profile/BepInEx/cache" "$profile"/BepInEx/LogOutput*
    if [ "$set_name" = mini ]; then
      find "$profile/BepInEx/plugins" "$profile/BepInEx/patchers" -mindepth 1 -maxdepth 1 \
        ! -name MMHOOK ! -name '*HookGenPatcher' ! -name '*RoR2BepInExPack' ! -name '*FixPluginTypes*' ! -name '*R2API*' ! -name '*Risk_Of_Options' -exec rm -rf {} +
    fi
  fi
  mkdir -p "$profile/BepInEx/plugins/PersonalLoot"
  cp "$root"/${LAB_DLL:-dll}/*.dll "$profile/BepInEx/plugins/PersonalLoot/"
  # WITHOUT_MOD=host starts that copy without PersonalLoot, and WITHOUT_MOD="host client" both. The clean set has the one from the zip.
  [[ " ${WITHOUT_MOD:-} " = *" $role "* || "$set_name" = clean ]] && rm "$profile/BepInEx/plugins/PersonalLoot/PersonalLoot.dll"
  rm -f "$profile"/BepInEx/LogOutput.log "$profile"/BepInEx/config/*PersonalLoot*.cfg
  [ -n "${LAB_CFG:-}" ] && [ "$role" = "${LAB_CFG_ROLE:-client}" ] && printf '%b' "$LAB_CFG" > "$profile/BepInEx/config/bbauti.PersonalLoot.cfg"
  data="$root/$role/game/Risk of Rain 2_Data"
  sed -i -E 's/^(\xEF\xBB\xBF)?volume_master .*/volume_master 0;/; s/^(intro|splash)_skip .*/\1_skip 0;/; s/^vsync_count .*/vsync_count 0;/; s/^window_mode .*/window_mode Window;/; s/^resolution .*/resolution '"$size"'x100;/; s/^fps_max .*/fps_max 500;/' "$data/Config/config.cfg"
  xauth=$(tr '\0' '\n' < /proc/$(pgrep -u "$USER" plasmashell | head -1)/environ | sed -n 's/^XAUTHORITY=//p')
  systemd-run --user --quiet --unit="ror2-$role" --collect -p TimeoutStopSec=8 -p RuntimeMaxSec=${LAB_SECONDS:-900} --working-directory="$root/$role/game" \
    -E DISPLAY=:0 -E XAUTHORITY="$xauth" -E WINEDLLOVERRIDES="winhttp=n,b;winealsa.drv=d;winepulse.drv=d" \
    -E STEAM_COMPAT_DATA_PATH="$root/$role/compat" -E STEAM_COMPAT_CLIENT_INSTALL_PATH="$HOME/.local/share/Steam" \
    -E SteamAppId=632360 -E SteamGameId=632360 -E LAB_ROLE=$role "${passed[@]}" \
    "$HOME/.local/share/Steam/steamapps/common/Proton 11.0/proton" waitforexitandrun "$root/$role/game/Risk of Rain 2.exe" \
    -screen-fullscreen 0 -screen-width ${size%x*} -screen-height ${size#*x} \
    --doorstop-enabled true --doorstop-target-assembly "Z:$profile/BepInEx/core/BepInEx.Preloader.dll"
done
