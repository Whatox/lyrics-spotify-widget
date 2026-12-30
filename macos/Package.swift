// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "LyricsSpotifyWidget",
    platforms: [
        .macOS(.v13)
    ],
    products: [
        .executable(name: "LyricsSpotifyWidget", targets: ["LyricsSpotifyWidget"])
    ],
    targets: [
        .executableTarget(
            name: "LyricsSpotifyWidget",
            path: "Sources/LyricsSpotifyWidget"
        )
    ]
)
