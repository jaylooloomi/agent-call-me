<h1 align="center">agent-call-me</h1>

<p align="center">
  <strong>Let your AI Agent call you when the work is done.</strong><br>
  Answer a Chinese voice notification on your locked screen, and press <b>1</b> to reply "Received".
</p>

<p align="center">
  <img src="https://img.shields.io/badge/version-0.4.0-informational" alt="version 0.4.0">
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux-lightgrey" alt="platform Windows | Linux">
  <img src="https://img.shields.io/badge/Python-3.10%2B-3776AB" alt="Python 3.10+">
  <a href="gateway/"><img src="https://img.shields.io/badge/tests-16%20passing-brightgreen" alt="tests 16 passing"></a>
  <a href="README.zh-TW.md"><img src="https://img.shields.io/badge/lang-%E7%B9%81%E9%AB%94%E4%B8%AD%E6%96%87-green" alt="lang 繁體中文"></a>
</p>

<p align="center">
  <a href="#quick-start">Quick start</a> ·
  <a href="#flow">How it works</a> ·
  <a href="#install">Manual install</a> ·
  <a href="#receipt">Key acknowledgement</a> ·
  <a href="#verification">Device verification</a>
</p>

<p align="center">
  <img src="docs/agent-call-design/ios-b-call-history.png" width="760" alt="Original B-version iPhone design mockup: the left side shows the Agent call history, the right side shows the answer and decline buttons">
  <br><sub>Original B-version interface design mockup. The actual incoming call is shown by Linphone and the phone's system.</sub>
</p>

<a id="quick-start"></a>
## Quick start

Give this sentence to an Agent that is running tests:

> Use `$call-owner` to call me when the tests finish. Say first whether they passed. If any failed, read out the first failed item. Finally, report whether I pressed 1.

| What you want to do | Skill to use |
| --- | --- |
| First-time install or switching computers | [`$agent-call-setup`](.agents/skills/agent-call-setup/SKILL.md) checks the environment, guides account setup, and simulates first; it dials only after you agree. |
| Already set up, and you want to notify the owner | [`$call-owner`](.agents/skills/call-owner/SKILL.md) dials once with the bound account and reports the key result. |

Both Skills are in the project's `.agents/skills/`. If the Agent does not load them automatically, ask it to read the matching `SKILL.md` directly. When calling from another project, give the full path to that file.

On Linux, the default is **PJSIP**, which needs no Docker. On Windows, the default is **Asterisk**. If you want Asterisk on Linux, add `--asterisk` during setup and `--backend sip` to each call.

**The default is the Edge TTS Taiwanese female voice `zh-TW-HsiaoChenNeural`.** The body text and the key prompt are sent to Microsoft for synthesis, including with `--dry-run`. Do not enter sensitive information. If synthesis fails, the CLI returns `validation_failed` with `stage=tts`, and it does not dial. For offline synthesis, set `$env:AGENT_CALL_TTS="offline"` in PowerShell (requires Microsoft Hanhan Desktop), or run `export AGENT_CALL_TTS=offline` on Linux (requires espeak-ng and sox). Set it to `edge` to switch back to the default.

```powershell
# Local simulation; the phone will not ring
agent-call-me --dry-run "All tests passed."

# Dial the owner right now
agent-call-me "All tests passed. You can check the deployment report now."
```

<a id="flow"></a>
## From a piece of text to one phone call

![The Agent passes text to the CLI, Windows or Linux synthesizes speech, PJSIP or Asterisk dials Linphone, and key 1 returns the acknowledgement](docs/agent-call-design/linphone-flow.svg)

1. **The Agent prepares the message.** It passes a Chinese broadcast of up to 35 seconds. The receiving account is bound in advance, so the Agent never needs to know the password.
2. **The computer dials.** On Windows or Linux, speech is synthesized by default through Edge TTS, and then PJSIP or Asterisk dials the Linphone app on your phone over SIP.
3. **You answer.** After the call connects, playback starts after about 2 seconds. When you hear "Incoming notification, please press 1 to confirm," open the call keypad and press **1**. After the prompt ends, the system waits at most 8 seconds and reads only one key.
4. **The Agent receives the result.** The CLI returns JSON so the Agent can tell playback completed apart from a key acknowledgement. If the result is unclear, it does not redial automatically.

<details>
<summary>View the original design mockups and early architecture</summary>

The designs below keep the original product concept. Only Linphone is supported for now, and no self-built phone app has been released.

| [A · Minimal call](docs/agent-call-design/ios-a-minimal-call.png) | [B · Call history](docs/agent-call-design/ios-b-call-history.png) | [C · Incoming call permissions](docs/agent-call-design/ios-c-agent-controls.png) |
| :---: | :---: | :---: |
| ![Minimal call design mockup](docs/agent-call-design/ios-a-minimal-call.png) | ![Call history design mockup](docs/agent-call-design/ios-b-call-history.png) | ![Incoming call permissions design mockup](docs/agent-call-design/ios-c-agent-controls.png) |

[The early backend architecture diagram](docs/agent-call-design/backend-architecture.png) is kept for reference on the design history. For the current deployment, follow the Linphone flow above and the installation guide below.

</details>

<a id="install"></a>
## Manual install

### 1. Prepare the computer and the phone

| Location | Requirements |
| --- | --- |
| Windows host | Windows PowerShell 5.1, Windows Python 3.10 or later, and access to Edge TTS |
| Linux host | Python 3.10 or later, and access to Edge TTS |
| Docker | Needed only for Asterisk. On Windows, run Docker from the WSL distribution named `Ubuntu` |
| Linphone | Two [Linphone accounts](https://subscribe.linphone.org/) you control: one for the computer to dial out, and one signed in on your phone to receive calls. The phone must allow notifications and incoming calls. |

Use the official Linphone app to answer calls; you do not need to build an iOS app yourself. Receive calls on official accounts. Third-party SIP accounts have [phone push notification limits](https://www.linphone.org/en/faq/).

### Linux default install (PJSIP, no Docker)

On Linux, PJSIP dials Linphone directly by default. Run the following from the project root. You need compatible Python packages, a writable `/dev/shm`, and system CA certificates. Local audio and key 1 were verified on Ubuntu x86_64 with Python 3.12. An iPhone received the call and rang. In another answer test, the user confirmed hearing the speech, and PJSIP received key 1.

```bash
python3 -m venv ~/.venvs/agent-call-me
source ~/.venvs/agent-call-me/bin/activate
python -m pip install ./gateway
agent-call-me --dry-run '你好，這是中文語音測試。'
```

The simulation uses a local SIP receiver and does not read any credentials. A real phone needs TLS access to `sip.linphone.org:5061` and UDP voice in both directions. After the simulation passes, if no account is set up yet, the owner runs `python -m agent_sip.linux` in a private terminal and enters the caller, the phone's account name, and the caller password. This creates or overwrites the plaintext config file `~/.config/agent-call-me/owner.json` (0600), with no Docker image binding. If Linux credentials already exist, you can reuse them without resetting. When using systemd credentials, only `caller`, `owner`, and `password` are needed.

Once you have dialing authorization, make one call with `agent-call-me '你好，這是來電測試。'`. You can also specify `--backend pjsip` explicitly. If the result is `unknown`, do not redial automatically.

### Linux optional Asterisk

The following uses Ubuntu as an example. Run it from the project root, under a trusted account that can run Docker. Windows users, skip to the next section.

```bash
sudo apt-get install python3-venv
python3 -m venv ~/.venvs/agent-call-me
source ~/.venvs/agent-call-me/bin/activate
python -m pip install ./gateway
docker build -t agent-call-sip-lab:tts ./gateway/asterisk
agent-call-me --backend sip --dry-run '你好，這是中文語音測試。'
```

After the call returns `ready`, run `python -m agent_sip.linux --asterisk` in your own interactive terminal. Enter the caller account, the phone account (only the part before @), and the caller SIP password, in that order. This creates or replaces `~/.config/agent-call-me/owner.json`, binds the current image ID, and does not dial. **This file is plaintext.** The directory permission is 0700 and the file permission is 0600. Use it only in a trusted private account. Do not paste it into chat, commit it to Git, or reuse the Windows DPAPI file.

For cloud services, systemd's `LoadCredentialEncrypted=owner.json:…` can provide JSON that contains `caller`, `owner`, `password`, and `image`. Get the image ID with `docker image inspect --format '{{.Id}}' agent-call-sip-lab:tts`. When `CREDENTIALS_DIRECTORY` is set, the CLI reads only `owner.json` from that directory. The running account must own it, and the group and others must have no access. Update the binding after rebuilding the image. The Agent can use the full path to the CLI in the virtual environment directly.

After the phone is signed in and the screen is locked, run `agent-call-me --backend sip '你好，這是來電測試。'`. If you get `validation_failed`, check the speech length, the tools, the Docker image, and the config file permissions.

### 2. Build on Windows and run a local trial

Run this from the project root in Windows PowerShell. When upgrading from an older version, first run `python -m pip uninstall agent-call-local` with the same Python, and build from a clean working directory so no old cache gets packaged.

```powershell
wsl.exe -d Ubuntu -e docker build -t agent-call-sip-lab:tts ./gateway/asterisk
python -m pip install --user ./gateway
agent-call-me --dry-run "中文語音測試"
```

Seeing `status=ready` means speech synthesis and the simulated call both passed. If the command cannot be found, run [Check-Setup.ps1](.agents/skills/agent-call-setup/scripts/Check-Setup.ps1) to see the full CLI path and any missing environment settings.

### 3. Bind the caller and receiving accounts

Replace the example account names with your own, and leave out `sip:` and `@sip.linphone.org`. Type the **caller account's** SIP password in the local window. Do not paste it into chat or write it into a command.

```powershell
.\gateway\asterisk\Save-Linphone.ps1 -Caller 'caller_name' -Owner 'owner_name'
```

The password is protected by Windows DPAPI. The binding is tied to the current user and the Docker image ID, so you must bind again after changing the image. Only let trusted programs in the same account use it. You can now lock the phone and test with the real-device command in [Quick start](#quick-start).

<a id="receipt"></a>
## How does the Agent know the notification was acknowledged?

An example of a real-device return value after key 1 was pressed:

```json
{
  "status": "sent",
  "media": "playback_completed",
  "acknowledged": true,
  "audible_confirmed": false,
  "backend": "pjsip"
}
```

| Return value | Result the Agent can report |
| --- | --- |
| `status=ready` | Local simulation passed; no real phone was dialed |
| `status=sent` and `acknowledged=true` | Playback finished and key 1 was received |
| `status=sent` and `acknowledged=false` | Playback finished; no key acknowledgement was received |
| `status=unknown` | The phone may have rung; the result cannot be confirmed; no automatic redial |

**To tell whether a reply was received, read `acknowledged`.** An exit code of 0 can also mean playback finished without a key press. The system cannot directly verify whether the phone's speaker produced sound, so `audible_confirmed` stays false even when a key press is received. A key press does not prove who answered, so do not use it to approve sensitive actions.

Dynamic text can be passed in through UTF-8 standard input with `agent-call-me -`. The old `agent-call` command and the `--backend sip` option still work. Each run dials only one call.

<a id="verification"></a>
## Verification record

| Test item | Result |
| --- | --- |
| iPhone incoming call on the locked screen | The owner confirmed it rang while the screen was locked |
| Five consecutive Chinese broadcasts on iPhone | 30 seconds between calls; the owner confirmed **5/5 had sound** |
| iPhone key acknowledgement (one more call) | Playback completed, key **1** received, and the CLI returned `acknowledged=true` |
| Simulated phone pressing 1, pressing 2, or pressing nothing | Only pressing 1 returned an acknowledgement |

The above is the Windows acceptance record. Separately, using WSL Ubuntu with the Edge TTS Taiwanese female voice, an iPhone was dialed. The user confirmed hearing the ring before answering and the Chinese speech after answering, and the system received key 1. Android has not been tested yet. For details, see the [Linphone implementation and test record](gateway/asterisk/README.md).

## License

MIT — free to use, modify, and use commercially; just keep the author credit and a link to this repo.

See [LICENSE](LICENSE). Author: jaylooloomi · Repo: https://github.com/jaylooloomi/agent-call-me
