#!/usr/bin/env bash
# Teste do multijogador com dois processos (anfitrião + convidado em 127.0.0.1).
#   ./tools/run_nettest.sh            → imprime as verificações e sai com erro se alguma falhar
cd "$(dirname "$0")/.."
source /home/user/tools/env.sh 2>/dev/null || true
LOG=$(mktemp -d)
rm -f ~/.local/share/CrystalExcavator/coop_*.json ~/.local/share/CrystalExcavator/nettest_host.json*
timeout 240 "$GODOT" --headless --path . -- --nettest=host > "$LOG/host.log" 2>&1 &
HOST=$!
sleep 2
timeout 240 "$GODOT" --headless --path . -- --nettest=client > "$LOG/client.log" 2>&1
CLIENT=$?
wait $HOST
HOSTRC=$?
grep -h "\[NetTest\]" "$LOG/host.log" "$LOG/client.log"
[ $HOSTRC -eq 0 ] && [ $CLIENT -eq 0 ] && grep -q "RESULTADO anfitrião: .* 0 falhas" "$LOG/host.log" && grep -q "RESULTADO convidado: .* 0 falhas" "$LOG/client.log"
