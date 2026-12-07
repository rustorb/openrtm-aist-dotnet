#!/bin/sh
# Regenerates the checked-in code of the IDL files with rustorb-idl -bcsharp
# (pinned in tools/rustorb-idl.txt):
#   src/OpenRTM.Aist/Idl   the RTC data types (BasicDataType.idl,
#                          ExtendedDataTypes.idl, InterfaceDataTypes.idl)
#   examples/SimpleService MyService.idl, with its operation table
#
#   OPENRTM_DIR=/opt/openrtm tools/gen-idl.sh
#
# OPENRTM_IDL_DIR: the directory of OpenRTM-aist's BasicDataType.idl
# (default $OPENRTM_DIR/include/openrtm-2.1/rtm/idl). RUSTORB_IDL: the
# compiler (default rustorb-idl).
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
idl=${RUSTORB_IDL:-rustorb-idl}
dir=${OPENRTM_IDL_DIR:-${OPENRTM_DIR:-/usr/local}/include/openrtm-2.1/rtm/idl}
"$idl" -bcsharp -C "$root/src/OpenRTM.Aist/Idl" -I"$dir" \
  "$dir/BasicDataType.idl" "$dir/ExtendedDataTypes.idl" "$dir/InterfaceDataTypes.idl"
"$idl" -bcsharp -Wboperations -C "$root/examples/SimpleService" "$root/examples/SimpleService/MyService.idl"
