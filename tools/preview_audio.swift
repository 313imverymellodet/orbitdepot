// Replaces a video's sound with a music file as AAC stereo at 44.1 kHz, 256 kbps (what Apple asks of app previews), and
// fades the last second. The video track is copied untouched.
// Usage: swift tools/preview_audio.swift <in.mp4> <music.wav> <out.mp4>
import AVFoundation

let a = CommandLine.arguments
let video = AVURLAsset(url: URL(fileURLWithPath: a[1]))
let music = AVURLAsset(url: URL(fileURLWithPath: a[2]))
let out = URL(fileURLWithPath: a[3])
try? FileManager.default.removeItem(at: out)

let length = video.duration
let vSrc = video.tracks(withMediaType: .video).first!
let mSrc = music.tracks(withMediaType: .audio).first!

let vReader = try AVAssetReader(asset: video)
let vOut = AVAssetReaderTrackOutput(track: vSrc, outputSettings: nil)
vReader.add(vOut)

let aReader = try AVAssetReader(asset: music)
aReader.timeRange = CMTimeRange(start: .zero, duration: length)
let aOut = AVAssetReaderAudioMixOutput(audioTracks: [mSrc], audioSettings: [
    AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 44100, AVNumberOfChannelsKey: 2,
    AVLinearPCMBitDepthKey: 16, AVLinearPCMIsFloatKey: false, AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false])
let params = AVMutableAudioMixInputParameters(track: mSrc)
let second = CMTime(seconds: 1, preferredTimescale: 600)
params.setVolumeRamp(fromStartVolume: 1, toEndVolume: 0, timeRange: CMTimeRange(start: length - second, duration: second))
let mix = AVMutableAudioMix()
mix.inputParameters = [params]
aOut.audioMix = mix
aReader.add(aOut)

let writer = try AVAssetWriter(outputURL: out, fileType: .mp4)
let vIn = AVAssetWriterInput(mediaType: .video, outputSettings: nil, sourceFormatHint: (vSrc.formatDescriptions.first as! CMFormatDescription))
vIn.transform = vSrc.preferredTransform
let aIn = AVAssetWriterInput(mediaType: .audio, outputSettings: [
    AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: 44100, AVNumberOfChannelsKey: 2, AVEncoderBitRateKey: 256000])
writer.add(vIn); writer.add(aIn)
vReader.startReading(); aReader.startReading()
writer.startWriting(); writer.startSession(atSourceTime: .zero)

// feed both tracks in turn until each runs out
var vDone = false, aDone = false
while !vDone || !aDone {
    if !vDone && vIn.isReadyForMoreMediaData {
        if let s = vOut.copyNextSampleBuffer() { vIn.append(s) } else { vIn.markAsFinished(); vDone = true }
    } else if !aDone && aIn.isReadyForMoreMediaData {
        if let s = aOut.copyNextSampleBuffer() { aIn.append(s) } else { aIn.markAsFinished(); aDone = true }
    } else { usleep(1000) }
    if writer.status == .failed { break }
}
let done = DispatchSemaphore(value: 0)
writer.finishWriting { done.signal() }
done.wait()
print(writer.status == .completed ? "wrote \(a[3])" : "failed: \(String(describing: writer.error))")
