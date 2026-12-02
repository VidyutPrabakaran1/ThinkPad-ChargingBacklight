# ThinkPad-ChargingBacklight

>Flash the ThinkPad keyboard backlight when the charger is plugged in.

An extremely lightweight Windows service that watches the power source and gives you a visible "plugged in"
cue without the Lenovo on-screen popup.

**Behaviour on AC plug-in:**

| Light status | What happens                            |
| ------------ | --------------------------------------- |
| Off          | Flashes **High** for ~1 s, then **off**         |
| Low          | Flashes **Off** for ~1 s, then back to **low**  |
| High         | Flashes **Off** for ~1 s, then back to **high** |

Unplugging does nothing.

## Requirements

|                 |                                                                                                                                                                                              |
| --------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| OS              | Windows 10 or 11, x64                                                                                                                                                                        |
| Hardware        | ThinkPad with a backlight keyboard (developed and tested on a **T14 Gen 2i, 20W1**)                                                                                                       |
| Lenovo software | Lenovo Vantage with the ThinkKeyboard add-in, which provides `Keyboard_Core.dll` and the PM driver. If Vantage is removed, put a copy of `Keyboard_Core.dll` next to `ChargingBacklight.exe` |
| Runtime         | .NET Framework 4.8 - included in Windows 10 1903+ and Windows 11, so there is nothing to install                                                                                             |
| Privileges      | Administrator **only** for install/uninstall (service creation, Program Files)                                                                                                               |
| Optional        | Lenovo's `TPHKLOAD` service ("Lenovo Hotkey Client Loader"). It is muted for the flash so the popup stays hidden; without it the flash still works, but the popup may show                   |
|                 |                                                                                                                                                                                              |

## Install Instructions

**1) Download**
- Clone the repo using `git clone https://github.com/VidyutPrabakaran1/ThinkPad-ChargingBacklight.git`
 or download the source code ZIP file from the latest release tag and extract it.

**2) Build & Install**

Open an elevated Powershell window in the same folder that you cloned/extracted and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

**3) Plug the charger in and verify the backlight flashes.**
- You can change the service's startup behaviour via Windows Services.

## Commands

```
ChargingBacklight.exe            run in the foreground (test mode, Ctrl+C to quit)
ChargingBacklight.exe flash      one test flash right now
ChargingBacklight.exe start      start the Windows service (admin)
ChargingBacklight.exe stop       stop the Windows service (admin)
ChargingBacklight.exe status     service / dll / light / power / OSD state
ChargingBacklight.exe install    register + start the service (admin)
ChargingBacklight.exe uninstall  stop + remove the service (admin)
ChargingBacklight.exe osd on|off show or hide Lenovo popups (admin to change)
```

## Upgrade (if a newer version is released)

- Run `powershell -ExecutionPolicy Bypass -File .\install.ps1` again with the newer files. It stops the service, replaces the exe and starts it.

## Uninstall

Open an elevated Powershell window in the same folder that you cloned/extracted and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

If you no longer have the zip, run the installed exe from an **elevated** prompt:

```powershell
& 'C:\Program Files\ChargingBacklight\ChargingBacklight.exe' uninstall
```

## License & Acknowledgements

- MIT - see [LICENSE](https://github.com/VidyutPrabakaran1/ThinkPad-ChargingBacklight/blob/main/LICENSE)
- Not affiliated with Lenovo. This uses Lenovo's own backlight library.
