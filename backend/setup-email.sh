#!/usr/bin/env bash
# Connects the API to a Gmail account, so it can send verification codes and event emails.
# The account needs 2-Step Verification and an App password: https://myaccount.google.com/apppasswords
# The password is saved only in this computer's .NET user secrets, never in the repository.
set -euo pipefail
cd "$(dirname "$0")"

read -rp "Gmail address that sends the emails: " address
read -rsp "App password (16 letters, hidden while you type): " password
echo
password=${password//[[:space:]]/}
if [[ ! $address =~ ^[^[:space:]\"\\]+@[^[:space:]\"\\]+$ || ! $password =~ ^[A-Za-z]{16}$ ]]; then
  echo "Enter a full email address, and the 16-letter App password (not your normal Gmail password)." >&2
  exit 1
fi

echo "Sending a test email to $address ..."
message=$(printf 'From: VolunteerHub <%s>\r\nTo: <%s>\r\nSubject: VolunteerHub test email\r\n\r\nThe email settings work.\r\n' "$address" "$address")
# The login goes through a file descriptor, so other programs cannot see it.
# Port 465, because some networks let port 587 connect but never answer.
status=0
curl --silent --show-error --max-time 30 --url smtps://smtp.gmail.com:465 \
  --config <(printf 'user = "%s:%s"\n' "$address" "$password") \
  --mail-from "$address" --mail-rcpt "$address" --upload-file - <<<"$message" || status=$?
if ((status == 67)); then
  echo "Gmail refused the login. Nothing was saved. Check the address and the App password." >&2
  exit 1
elif ((status != 0)); then
  echo "The test email was not sent (curl error $status). Nothing was saved. Check the internet connection, or try another network." >&2
  exit 1
fi

printf '{"Smtp:Host":"smtp.gmail.com","Smtp:Port":"465","Smtp:UseSsl":"true","Smtp:FromName":"VolunteerHub","Smtp:FromAddress":"%s","Smtp:Username":"%s","Smtp:Password":"%s"}' \
  "$address" "$address" "$password" |
  dotnet user-secrets --project VolunteerHub.API set >/dev/null
echo "Done. Check the inbox for the test email, then restart the API."
