# TANREN Metsuke

![Status](https://img.shields.io/badge/status-alpha-orange)

**TANREN** (鍛錬) is a Japanese word for forging metal. You heat it, hit it, and repeat until it becomes something better. Training works the same way. You show up, you lift, and you build on what you did last time.

**Metsuke** (目付) means gaze. This app is where you look back at it all.

<p align="center"><img src="TANREN-Metsuke/Assets/metsuke.png" alt="Metsuke" width="256" height="256"/></p>

---

A simple workout viewer for Windows. Log your workouts on your phone with [TANREN Kiroku](https://github.com/kar-dim/TANREN-Kiroku), sync them to your PC, look at your charts. That's pretty much it!

## What you can do

- See which muscles you train the most (and which ones you forgot about) on a body map
- Follow any exercise over time: max weight, max reps or total volume
- Check your volume per workout or per week, and click a workout to see everything you did that day
- See how your sets are split between muscle groups
- Look up your personal records
- Use kg or lb, and choose how much the secondary muscles count

Sets with no added weight count for your rep records but not for the volume. The app doesn't know how much you weigh!

## Screenshots

<p align="center">
  <img src="readme_screenshots/pic1.jpg" width="800"/>
</p>
<p align="center">
  <img src="readme_screenshots/pic2.jpg" width="800"/>
</p>
<p align="center">
  <img src="readme_screenshots/pic3.jpg" width="800"/>
</p>
<p align="center">
  <img src="readme_screenshots/pic4.png" width="800"/>
</p>
<p align="center">
  <img src="readme_screenshots/pic5.png" width="800"/>
</p>
<p align="center">
  <img src="readme_screenshots/pic6.png" width="800"/>
</p>
<p align="center">
  <img src="readme_screenshots/pic7.png" width="800"/>
</p>

## Getting started

You need Windows 10 or newer (x64) and the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). If you have a self-contained build, .NET is already inside.

1. Open the Sync tab on your PC
2. Scan the QR code with Kiroku on your phone
3. That's it, go look at your charts

Your phone and your PC need to be on the same network. If they can't find each other, pick another network adapter in the Sync tab, refresh the connection and scan the new code.

## Your data

Your workouts are plain JSON files on your PC, in `%APPDATA%/TANREN/workouts/`. No cloud, no account, no internet. They are yours, do whatever you want with them.

When a sync changes something, the old files go to `%APPDATA%/TANREN/sync-backups/`. The last 20 copies stay there in case you need them. Still, keep a backup of your phone too!

## How the sync works

This part is for the curious. Here is what the two apps say to each other:

```mermaid
sequenceDiagram
    autonumber
    actor User
    participant Desktop as TANREN-Metsuke (PC)
    participant Mobile as TANREN-Kiroku (Phone)

    User->>Desktop: Open the Sync tab
    Desktop->>Desktop: Make a new certificate (RSA-2048 X509) and token
    Desktop->>Desktop: Start listening on a free port
    Desktop->>Desktop: Show the QR code
    User->>Mobile: Open the Sync screen and scan the QR code
    Mobile->>Desktop: GET /ping (TLS Pinned, Authorization: Bearer <token>)
    Desktop-->>Mobile: 200 OK {"ok": true, "protocolVersion": 2}
    Mobile->>Mobile: Check all the files and take a snapshot of them
    Mobile->>Desktop: POST /sync/manifest (v2, complete=true, files + SHA256 hashes)
    Desktop->>Desktop: Compare the hashes with the local files
    Desktop->>Desktop: Find what needs to be removed, don't touch anything yet
    Desktop-->>Mobile: 200 OK {"sessionId": "...", "needed": ["2026-09-26.json"], "deleted": 0}
    opt deleted > 0
        Mobile->>User: Ask if it's ok to remove files from the PC
        Note over Desktop,Mobile: Nothing else is sent until the user says yes. If they cancel, it ends here
    end
    loop For each needed file
        Mobile->>Desktop: POST /sync/upload {"sessionId": "...", "filename": "...", "content": {...}}
        Desktop->>Desktop: Check the hash and the JSON, put the file in a temp folder
        Desktop-->>Mobile: 200 OK {"ok": true}
    end
    Mobile->>Desktop: POST /sync/complete {"sessionId": "..."}
    Desktop->>Desktop: Swap in the new data, keep the old data as a backup
    Desktop->>Desktop: Reload the UI once if something changed
    Desktop-->>Mobile: 200 OK {"ok": true}
    Mobile-->>User: "Sync Complete!"
```

The connection is encrypted, with a new certificate and a new token every time. The PC only listens while the Sync tab is open, but if you leave in the middle of a transfer it will finish first. And if a transfer fails or gets cancelled, the data on your PC stays as it was.