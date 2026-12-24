<h1 align="center">agent-call-me</h1>

<p align="center">
  <strong>Let your AI Agent call you when the work is done.</strong><br>
  Answer a Chinese voice notification on your locked screen, and press <b>1</b> to reply "Received".
</p>

<p align="center">
  <img src="https://img.shields.io/badge/version-0.5.0-informational" alt="version 0.5.0">
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux-lightgrey" alt="platform Windows | Linux">
  <img src="https://img.shields.io/badge/Python-3.10%2B-3776AB" alt="Python 3.10+">
  <a href="README.zh-TW.md"><img src="https://img.shields.io/badge/lang-%E7%B9%81%E9%AB%94%E4%B8%AD%E6%96%87-green" alt="lang 繁體中文"></a>
</p>

<p align="center">
  <strong>Supported agents</strong><br>
  <a href="#quick-start"><img src="https://img.shields.io/badge/OpenAI%20Codex-176B56" alt="OpenAI Codex"></a>
  <a href="#quick-start"><img src="https://img.shields.io/badge/Claude%20Code-A6482B" alt="Claude Code"></a>
  <a href="#quick-start"><img src="https://img.shields.io/badge/Google%20Antigravity-245BBC" alt="Google Antigravity"></a>
</p>

<p align="center">
  <a href="#install">1. Install and configure</a> ·
  <a href="#quick-start">2. Ask your agent to call you</a> ·
  <a href="#screenshots">3. Screenshots &amp; flow</a>
</p>

<p align="center">
  <a href="https://cdn.jsdelivr.net/gh/jaylooloomi/agent-call-me@main/docs/media/agent-call-intro.mp4"><img src="docs/media/agent-call-demo.gif" width="820" alt="Animated demo of agent-call-me: AI Agent finishes tests, places a Linphone SIP call, plays Mandarin voice on the locked phone screen, and receives DTMF key 1 confirmation"></a>
  <br>
  <sub>
    Interactive workflow animation · <a href="https://cdn.jsdelivr.net/gh/jaylooloomi/agent-call-me@main/docs/media/agent-call-intro.mp4">▶ Watch full HD intro video with Mandarin voice &amp; DTMF audio (MP4)</a><br>
    Visual preview of the end-to-end flow. Actual incoming calls are displayed by Linphone and your phone's system UI.
  </sub>
</p>

<a id="install"></a>

## 1. Install and configure

Create two [Linphone accounts](https://subscribe.linphone.org/). Use one for outgoing calls from your computer. Sign in to the other in the Linphone app on your phone and allow notifications and incoming calls.

Open this project on your computer and give your agent this prompt:

> Read [.agents/skills/agent-call-setup/SKILL.md](.agents/skills/agent-call-setup/SKILL.md), install the tools, and run a local simulation. Let me enter my password in my own terminal. Don't call me yet.

<details>
<summary>Manual setup on Windows or Linux</summary>

Run these commands from the project root with Python 3.10 or later. Ubuntu needs `python3-venv` and `ca-certificates`. Wait for `ready` before entering credentials. Skip account setup if already configured.

**Windows PowerShell** (requires a WSL distribution named `Ubuntu`)

```powershell
wsl.exe -d Ubuntu -e /bin/sh -c 'python3 -m venv ~/.venvs/agent-call-me && ~/.venvs/agent-call-me/bin/python -m pip install ./gateway'
python -m pip install --user ./gateway
.\.agents\skills\call-owner\scripts\Invoke-OwnerCall.ps1 -Message 'Test'
```

Replace the placeholders with the caller and recipient usernames before the @ sign. Windows encrypts the password and passes it to WSL in plaintext at call time. Use a trusted Ubuntu environment.

```powershell
.\gateway\agent_sip\Save-Linphone.ps1 -Caller 'caller_name' -Owner 'owner_name'
```

**Linux**

```bash
python3 -m venv ~/.venvs/agent-call-me
source ~/.venvs/agent-call-me/bin/activate
python -m pip install ./gateway
agent-call-me --dry-run '你好，這是中文語音測試。'
```

For first-time setup run `python -m agent_sip.linux`. Credentials are stored in plaintext in `~/.config/agent-call-me/owner.json` (0600).

</details>

<a id="quick-start"></a>

## 2. Ask your agent to call you

Give your agent one of these prompts. If it can't find `$call-owner`, ask it to read the [calling instructions](.agents/skills/call-owner/SKILL.md) first.

**Test the phone connection**

> Use $call-owner to call me once now. Say “你好，這是測試來電。” After the call, tell me whether you received key 1.

**Report when work finishes**

> When the tests finish, use $call-owner to call me once. Tell me in Chinese how many passed and failed. If any failed, read the name of the first failed test.

**Call only when something needs attention**

> Call me only if this deployment fails. Tell me in Chinese which step failed. If it succeeds, just reply in chat.

Answer and wait for the voice prompt before pressing **1**. The agent reports whether it received the key press. It won't redial automatically if the result is unclear.

By default, Microsoft processes the message for speech synthesis. Keep sensitive information out of the message. For offline speech, ask your agent to install `espeak-ng` and `sox` in Linux or WSL and set `AGENT_CALL_TTS=offline` before running the command.

<a id="screenshots"></a>

## 3. Screenshots & flow

**Agent CLI to locked-screen incoming call**

<p align="center">
  <img src="docs/media/screenshot-overview.png" width="820" alt="Unified overview showing the AI Agent terminal invoking agent-call-me on the left and the incoming Linphone call on the locked iPhone screen on the right">
</p>

**Phone experience: ring, Mandarin TTS playback, and press 1 to confirm**

<p align="center">
  <img src="docs/media/screenshot-call-flow.png" width="820" alt="Three consistent iPhone screens: lock screen incoming call, Mandarin voice notification playback, and numeric keypad pressing 1 for DTMF confirmation">
</p>

**Architecture & DTMF feedback loop**

<p align="center">
  <img src="docs/media/screenshot-architecture.png" width="820" alt="System architecture diagram: AI Agent CLI to Mandarin TTS, PJSIP TLS/SRTP worker, Linphone incoming call, and DTMF 1 confirmation returning acknowledged true">
</p>

> Want the full narrated walkthrough? Download or play the [HD intro video (`docs/media/agent-call-intro.mp4`)](https://cdn.jsdelivr.net/gh/jaylooloomi/agent-call-me@main/docs/media/agent-call-intro.mp4) featuring the actual `zh-TW-HsiaoChenNeural` voice prompt and DTMF key `1` confirmation.

