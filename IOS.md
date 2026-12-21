# Publishing ORBIT DEPOT on the App Store

The iOS app is the same offline game as the Android one: AdMob rewarded videos for the Power Pack and the 2× welcome-back bonus (after Google's consent form and Apple's tracking prompt), a one-time **Remove Ads** pass with a **Restore** button, a pause menu (the **II** button), haptics and the iOS share sheet. Unity on Windows exports an Xcode project; a Mac signs, archives and uploads it.

| | |
|---|---|
| App name | ORBIT DEPOT |
| Bundle ID | `com.mellovibes.orbitdepot` (permanent once uploaded) |
| Minimum iOS | 15.0, iPhone only (portrait or landscape, full screen; iPads run it in iPhone mode) |
| In-app purchase | `orbitdepot.remove_ads` (Google Play: `remove_ads`), non-consumable, $2.99 |

## 1. One-time Apple setup

1. **developer.apple.com → Certificates, IDs & Profiles → Identifiers → +** → App IDs → App → Bundle ID (explicit) `com.mellovibes.orbitdepot`. Leave capabilities at the defaults (In-App Purchase is on by default).
2. **App Store Connect → Apps → + New App**: iOS, name `ORBIT DEPOT`, the bundle ID above, SKU `orbitdepot`.
3. In the app: **Monetization → In-App Purchases → +** → Non-Consumable, reference name `Remove Ads`, product ID `orbitdepot.remove_ads` (product IDs must be unique across the Apple account, and Milky Space Diner has `remove_ads`), price $2.99, display name "Remove Ads", description "Get every reward instantly, no videos.", plus a review screenshot of the pause menu's NO ADS button. Sign the **Paid Apps agreement** (Business) first, or the product never loads.
4. **AdMob → Apps → Add app → iOS** (not listed yet) → name ORBIT DEPOT → add a **Rewarded** ad unit. Paste the iOS app ID and unit ID into `IosAppId` / `IosRewardedId` in `unity/Assets/Scripts/Ads.cs`.
5. Your **Team ID** (developer.apple.com → Membership, 10 characters) goes in `MV_APPLE_TEAM` so the export turns on automatic signing. It isn't secret.

## 2. Export the Xcode project (Windows)

```powershell
$env:MV_APPLE_TEAM = "ABCDE12345"
& "C:\Program Files\Unity\Hub\Editor\6000.6.3f1\Editor\Unity.exe" -batchmode -nographics -buildTarget iOS -projectPath unity -executeMethod IosBuild.Export -buildNumber 1 -quit -logFile ios.log
```

- Output: `ios\orbitdepot\`. Search `ios.log` for `IOS EXPORT OK`.
- `-testAds` exports a build that still uses Google's test ad IDs (fine for TestFlight, not for review).
- Every upload needs a higher `-buildNumber`. Bump `Version` in `IosBuild.cs` for user-visible versions.
- Copy the whole `ios\orbitdepot` folder to the Mac (zip it; iCloud Drive, AirDrop or a USB stick).

## 3. Build and upload (Mac)

One-time: install **Xcode** from the App Store, sign in with your Apple ID (Xcode → Settings → Accounts), and install CocoaPods: `brew install cocoapods` (or `sudo gem install cocoapods`).

```bash
cd ~/Downloads/orbitdepot   # the copied ios/orbitdepot folder
pod install                 # fetches the Google Mobile Ads and consent SDKs
open Unity-iPhone.xcworkspace   # the .xcworkspace, not the .xcodeproj
```

In Xcode:

1. Select the **Unity-iPhone** target → **Signing & Capabilities** → Team = your team, "Automatically manage signing" on. Do the same for **UnityFramework** if it asks.
2. Pick **Any iOS Device (arm64)** as the destination, then **Product → Archive**.
3. In the Organizer: **Distribute App → App Store Connect → Upload**.
4. After processing (10–30 min) the build shows in App Store Connect → **TestFlight**. Add yourself as an internal tester and install it through the TestFlight app.

## 4. Check on an iPhone (TestFlight)

Haptics and Share work; nothing sits under the notch or the home bar; "Allow tracking?" shows once on first launch (after Google's consent form in the EEA/UK); the Power Pack (BONUS READY · AD) plays a video and starts 2× packing; **II** pauses and switching apps pauses; the floor fits in portrait and landscape; NO ADS (pause menu) buys the pass with a Sandbox account, after which the Power Pack says FREE, and RESTORE brings it back after reinstalling.

## 5. App Store Connect before review

| Section | Answer |
|---|---|
| Privacy Policy URL | `https://play.mellovibes.io/privacy` |
| App Privacy → Data collection | **Yes**: use the table in `store/app-store.md` |
| Age rating | 4+ (no violence, no mature themes); declare in-app purchases and ads |
| Category | Games → Simulation (secondary: Casual) |
| Screenshots | `store/app-store/iphone-6.3` and `iphone-6.9`. No iPad screenshots: 1.0 is iPhone only |
| Export compliance | Answered in the build (`ITSAppUsesNonExemptEncryption = NO`) |

Then **Add for Review** with the build, the `orbitdepot.remove_ads` in-app purchase attached to the version, and submit. After approval, link the app in AdMob (**Apps → app → Add store**) so full ad serving starts.

## 6. Analytics (Firebase)

The App Store build sends gameplay events to Firebase Analytics (project **Mello Vibes Games**, `mello-vibes-games`): tutorial steps, missions, daily rewards, quests, unlocks, video taps and rewards, `video_unavailable` (a video button tapped with no ad loaded) and the NO ADS button, offer and purchase. Firebase adds first opens, sessions, retention and App Store purchases itself, and AdMob ad revenue through the AdMob link. The pod is `FirebaseAnalytics/Core`, which never collects Apple's advertising ID, and ad personalization from analytics is off.

- The config file is **not in git** (it holds the Firebase API key). Keep it at `~/keys/firebase/<game>/GoogleService-Info.plist`, or point `MV_FIREBASE_DIR` at another folder with the same layout. `IosBuild` copies it into the Xcode project; without it the game builds and runs with analytics off (the export log says which).
- Get the file from Firebase console → Project settings → Your apps → the game's iOS app → GoogleService-Info.plist.
- See events live: launch with Firebase debug mode on, then Firebase console → Analytics → DebugView.
- App Store Connect → App Privacy must list analytics use before shipping a build with the config.
