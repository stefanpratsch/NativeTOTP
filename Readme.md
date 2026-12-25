# NativeTotp

NativeTotp adds a live one-time password and countdown to the KeePass 2.x entry list. A cell such as `482913 (23 s)` shows the current code and how long it remains valid. Double-click to copy the digits, or display a locally generated QR code to set up another device.

The plugin reads KeePass’s built-in TOTP fields. Existing entries need no migration.

## Table of contents

- [Configuration](#configuration)
  - [Install or update](#install-or-update)
  - [Enable the column](#enable-the-column)
  - [Set up another device](#set-up-another-device)
- [Fields and behavior](#fields-and-behavior)
  - [Secret fields](#secret-fields)
  - [Optional settings](#optional-settings)
  - [Privacy and troubleshooting](#privacy-and-troubleshooting)
- [Compiling](#compiling)
  - [Windows](#windows)
  - [Linux with Mono](#linux-with-mono)
- [Requirements](#requirements)
- [License](#license)

## Configuration

### Install or update

If you downloaded the source code, [build the PLGX package](#compiling) first.

1. In KeePass, open **Tools → Plugins → Open Folder**. Leave the folder open.
2. Exit KeePass completely, including the tray icon.
3. Move any older NativeTotp `.plgx` or `.dll` files out of the plugin folder and its subfolders. Copy just the new `.plgx` file into the plugin folder.
4. Restart KeePass. Check that **NativeTotp** appears under **Tools → Plugins**.

### Enable the column

1. Open **View → Configure Columns** and select **TOTP (Time Left)**. If you upgraded from a version with a German column heading, deselect the old column and select the new one.
2. Leave masking off for this column if you want to see the digits. Widen it until the countdown fits.
3. Select an entry that already uses KeePass TOTP. Compare its code with **Show Time-Based OTP** in KeePass.

To configure a new entry, open it for editing, choose **Tools → OTP Generator Settings → Time-Based (TOTP)**, and enter the setup details supplied by the service. Save the entry in KeePass.

The column refreshes once per second while the list is visible. Double-clicking an unmasked cell recalculates the current code and copies only the digits. KeePass applies its clipboard policy and clearing timer.

### Set up another device

> **Keep the QR code private.** It contains the long-term secret. Anyone who scans it can generate future codes. Stop screen sharing before opening it.

1. In the authenticator app on your other device, choose the option to scan a QR code.
2. In KeePass, right-click a single TOTP entry and choose **TOTP → Show QR Code**. This works even if the column is hidden.
3. Scan the code, then press **Esc** or click **Close**. The window also closes after 60 seconds, when it loses focus, or when KeePass locks.
4. Compare the codes on both devices now and after the next refresh. Scanning adds another copy of the secret. Closing the window does not revoke either copy.

## Fields and behavior

### Secret fields

Use exactly one of these [native KeePass fields](https://keepass.info/help/base/placeholders.html#otp) per entry. Keep the secret field itself hidden in the entry list.

| Field | Encoding |
| --- | --- |
| `TimeOtp-Secret-Base32` | Base32, with or without padding |
| `TimeOtp-Secret-Base64` | Base64 |
| `TimeOtp-Secret-Hex` | Hexadecimal, two characters per byte |
| `TimeOtp-Secret` | UTF-8 text |

### Optional settings

| Field | Accepted values | Default |
| --- | --- | --- |
| `TimeOtp-Length` | 1–8 digits | `6` |
| `TimeOtp-Period` | Positive whole seconds | `30` |
| `TimeOtp-Algorithm` | `HMAC-SHA-1`, `HMAC-SHA-256`, `HMAC-SHA-512` | `HMAC-SHA-1` |

NativeTotp uses the system clock for both the code and the countdown. It ignores HOTP counters and other plugins’ OTP fields.

When you request a QR code, NativeTotp encodes the secret, algorithm, digit count, and period in an [`otpauth://totp` URI](https://github.com/google/google-authenticator/wiki/Key-Uri-Format). It uses the entry title as the issuer and the user name as the account label. Empty values default to `KeePass` and `TOTP`, respectively. Labels are limited to 256 characters, and colons become hyphens. KeePass placeholders remain literal.

### Privacy and troubleshooting

NativeTotp generates QR codes in memory without a network request, temporary image, or clipboard copy. It does not read the password, notes, or URL. It has no code to create, edit, save, or migrate entries. KeePass runs plugins in its own process and does not enforce read-only access for individual plugins.

| Symptom | What to check |
| --- | --- |
| Blank cell | Check for a missing or malformed secret, multiple populated secret fields, or invalid settings. |
| Codes disagree | Synchronize the device clocks and check that the authenticator supports the configured algorithm, length, and period. |
| **Show QR Code** is disabled | Unlock the database and select exactly one entry with a TOTP secret. KeePass must allow password display and export. |
| The plugin is missing | Check the plugin folder, restart KeePass, and verify that the build retains `[assembly: AssemblyProduct("KeePass Plugin")]`. |

## Compiling

Run the commands from the repository root, next to this file. Adjust the KeePass path for your installation. Pass only the [NativeTotp](NativeTotp/) source directory to the packager. KeePass includes every file in that directory.

### Windows

Use PowerShell with a clean copy of the source tree.

```powershell
$keepass = "C:\Program Files\KeePass Password Safe 2\KeePass.exe"
$source = (Resolve-Path ".\NativeTotp").Path
Start-Process -FilePath $keepass -Wait -ArgumentList "--plgx-create `"$source`" --plgx-prereq-kp:2.57"
```

### Linux with Mono

```bash
mono /usr/lib/keepass2/KeePass.exe --plgx-create "$PWD/NativeTotp" --plgx-prereq-kp:2.57
```

Both commands create `NativeTotp.plgx` in the repository root. [Install the package](#install-or-update) to use it. KeePass compiles the bundled C# source locally on first load. See the [KeePass plugin development guide](https://keepass.info/help/v2_dev/plg_index.html) for packaging options.

## Requirements

- [KeePass Password Safe](https://keepass.info/download.html) 2.57 or later. NativeTotp targets the KeePass 2.x plugin API and does not run in KeePassXC.
- A working KeePass runtime with PLGX compilation support. On Linux, some distributions require `mono-complete`.
- No extra QR library, web service, or Visual Studio installation is required for the PLGX build.

