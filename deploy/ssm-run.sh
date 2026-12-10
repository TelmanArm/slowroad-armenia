#!/usr/bin/env bash
# Runs a shell command on the EC2 server through SSM and waits for it.
# Usage: ssm-run.sh <instance-id> "<command>"
set -euo pipefail
ID="$1"; CMD="$2"

# SSM runs commands as root with HOME unset; docker login and compose need it.
CMD="export HOME=/root; $CMD"

CMD_ID=$(aws ssm send-command \
  --instance-ids "$ID" \
  --document-name AWS-RunShellScript \
  --parameters "$(jq -n --arg c "$CMD" '{commands: [$c], executionTimeout: ["1800"]}')" \
  --query Command.CommandId --output text)
echo "SSM command: $CMD_ID"

while true; do
  STATUS=$(aws ssm get-command-invocation --command-id "$CMD_ID" --instance-id "$ID" \
           --query Status --output text 2>/dev/null || echo Pending)
  case "$STATUS" in
    Pending|InProgress|Delayed) sleep 5 ;;
    *) break ;;
  esac
done

aws ssm get-command-invocation --command-id "$CMD_ID" --instance-id "$ID" \
  --query '[StandardOutputContent, StandardErrorContent]' --output text
echo "Status: $STATUS"
[ "$STATUS" = "Success" ]
