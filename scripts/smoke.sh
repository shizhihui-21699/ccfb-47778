#!/usr/bin/env bash
# 井身结构设计助手一键自检: 还原/构建/全量测试/内置 demo/样例文件设计。
# 用法: bash scripts/smoke.sh
set -euo pipefail
cd "$(dirname "$0")/.."

echo "==> dotnet build solution"
dotnet build WellStructureAssistant.sln -v q

echo "==> dotnet test"
dotnet test WellStructureAssistant.sln --no-build

echo "==> CLI demo (假模型 Agent 全链路)"
dotnet run --project src/WellDesign.Cli --no-build -- demo > /tmp/well-assistant-demo.txt
grep -q "推荐: 6 层套管, 造价 1640.1 万元" /tmp/well-assistant-demo.txt
grep -q "KickContainment" /tmp/well-assistant-demo.txt
echo "    demo 输出关键结论校验通过 -> /tmp/well-assistant-demo.txt"

echo "==> CLI design samples/offset-well-a1.json --json"
dotnet run --project src/WellDesign.Cli --no-build -- design samples/offset-well-a1.json --json \
  | python3 -I -c "import json,sys; d=json.load(sys.stdin); assert d['recommended']['seatDepthsM']==[250,900,2600,3400,4200,5000]; print('    sample JSON 推荐鞋位校验通过')"

echo "SMOKE OK"
