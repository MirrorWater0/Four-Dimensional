# Run from the repository root with PowerShell 7. No API call without -Submit.
# ./tools/generate_region_three_portraits.ps1 -Enemy BellLeviathan -Submit
param(
    [string[]]$Enemy,
    [switch]$Submit
)
$ErrorActionPreference = 'Stop'
$refs = @('FearWorm', 'Death', 'Armon') | ForEach-Object { "asset/EnemyCharater/$_.png" }
foreach ($ref in $refs) {
    if (-not (Test-Path -LiteralPath $ref)) { throw "Missing style reference: $ref" }
}
$output = 'asset/generated/region_three'
$subjects = [ordered]@{
    Eternity = 'ETERNITY, the Drowned God of the Clock Sea, a towering faceless cosmic leviathan deity. Broad imposing frontal figure slightly turned LEFT, full body in frame. Its head is a smooth elongated blank bone-white porcelain mask with NO features except a hairline vertical golden fissure. Behind the head is ONE great slender circular antique gold astrolabe halo like a broken clock, seen head-on, without numbers or text. A pair of crescent ivory shell horns sweep upward. Two enormous long ivory clawed hands carefully cup a tiny wrecked wooden sailing ship with torn pale sails in front of its dark chest as if cradling a precious offering. A single point of pale cyan light glows from within the wreck. Colossal shoulders like deep indigo manta wings edged in old gold. Body below the hands trails into a broad curling wave of midnight-blue and violet whale fins, like an ocean frozen in time, tapering to a few long sweeping points. No legs. Strong symmetry with asymmetrical flowing fins. One ship only in its hands, leave the ring empty for animated ship markers. No setting, no water surface, no floating debris.'
    GreedElite = 'GREED, the Abyssal Vault. A giant sinister flying giant clam, seen in three-quarter view from the front left, gaping open toward the LEFT. Two huge curved deeply fluted ivory shell halves tipped with antique gold and ink-blue edges enclose a yawning black-indigo velvety mouth. EXACTLY THREE equally sized bright round lustrous warm GOLD PEARLS in a shallow horizontal row, clearly separated and fully visible like the eyes of a monster in the dark mouth. No other pearls. A wrecked small wooden sailing ship embedded off center atop its upper shell, broken mast and one ragged midnight sail streaming right. A heavy broken brass anchor chain coils beneath it with a single anchor. Hanging indigo mantle and short hooked muscular tendrils, an imposing heavy silhouette, eerie and opulent, clean anime planes. No people. No ocean or other environment.'
    ObsessionElite = 'OBSESSION, the star tether hunter. A terrifying tall floating faceless deep-sea harpooner stalking LEFT, lithe adult nonhuman revenant in a dynamic forward lunge. Smooth ivory fish-skull helmet with a single narrow crimson eye slit and an exaggerated fan of swept-back lionfish spines and indigo fin membranes around the shoulders. Slender midnight indigo bony limbs and old gold collar, tapering into two very broad flowing navy fish tails instead of legs. Both clawed hands grip ONE large ivory and gold barbed whaling harpoon, diagonal across body, sharp hook tip aimed toward the lower LEFT. A single vivid CRIMSON cord tied to the harpoon sweeps around the silhouette in a sinuous open loop, thick enough to read against the green background. Keep harpoon and cord entirely inside frame. Silhouette like an angular predatory lionfish. No human skin, no face, no cloak, no second weapon.'
    BellLeviathan = 'A ghostly celestial humpback whale curving in the air. Head at left and below, tail flukes sweeping up at the right in an elegant C silhouette. A huge smooth bone-white skull brow, tiny glacial blue eye, long dark indigo flippers and two broad ivory arches surround an OPEN HOLLOW BELLY framing ONE very obvious antique brass temple BELL with a hanging clapper. Make the bell clearly readable and integral to its body, suspended between the ribs in negative space. Melancholy heavy silhouette. No water.'
    LanternMedusa = 'An uncanny floating abyssal jellyfish lantern. A single round pale translucent blue glass umbrella dome, inside which hangs a luminous warm gold miniature sun like the yolk of an egg, with an indigo scalloped mantle curling up at the left. Three long sinuous midnight-blue tentacles ending in small pointed golden light bulbs of different lengths and two thick curling ivory oral arms. Elegant asymmetric S silhouette like an antique hanging lamp. No human or face.'
    Lightseeker = 'An eyeless lean alien sighthound prowling toward the LEFT on four thin angular legs, front paws low, arched hindquarters high to the right. Dark midnight-blue smooth muscular body, ivory bone mask for a snout with a toothy grin. A large tilted antique brass searchlight ring encircles its head like a collar with a single very bright icy blue lens floating at its center. Long single ribbon tail curved up like a question mark. Dynamic predatory stance, absolutely unmistakable canine profile.'
    EchoNautilus = 'A strange living nautilus mollusc curled around a gigantic spiral shell. Mostly side profile, facing left. The shell is a huge round ivory logarithmic spiral intersected by two offset floating concentric brass tuning rings and one prominent blue luminous pearl at the inner coil. Dark indigo head with a lone small eye and a few thick dark blue cephalopod arms streaming in graceful hook shapes from the lower left. Round asymmetric silhouette like an antique astrolabe.'
    PhaseRay = 'An alien celestial manta ray in flight, no legs, nose toward lower left, seen in 3/4 from above. TWO extremely wide swept triangular fins forming one flowing diamond silhouette, one tip above, the other dipping low, two curled white cephalic fins framing the small head, very long thin whip tail ending at upper right. A single incomplete thin golden solar disc halo above its back. Midnight indigo dorsal wings with ivory underside edged in gold, only three little white stars connected by a simple line like a constellation on one wing. Majestic elegant banked pose.'
    Chronomoth = 'A bizarre giant lunar moth suspended in the air. Two pairs of broad pale ivory moth wings with deep indigo ink tips, one pair of very long curling lower swallowtails. A narrow dark insect body, two large curled feather-like antennae. Each huge upper wing has ONE very legible clock eyespot: a plain brass circle with one single dark clock hand and a cyan pivot, no numerals. Frontal view turned slightly to the left, wings fully extended in a tilted X silhouette. Eerie, not cute.'
    StarEater = 'A grotesque planet-eating deep sea angler, mostly a gigantic open vertical crescent jaw lined with six big pointed ivory teeth, facing LEFT. In the mouth is ONE perfectly round black eclipsed planet with a thin gold corona rim and a single tilted gold Saturn ring, half swallowed but clearly visible. A tiny icy blue eye high on the right. From the back and bottom of the bulky deep indigo jaw hang four long black-blue curling octopus tendrils. The planet in the jaws is the visual focus. Empty void monster, not a landscape.'
}
if (-not $Enemy) { $Enemy = $subjects.Keys }
foreach ($name in $Enemy) {
    if (-not $subjects.Contains($name)) { throw "Unknown enemy: $name" }
}
foreach ($name in $Enemy) {
    $dest = "$output/${name}_raw.png"
    # Multi-image replies are timestamped by the project API script. Never rebill a saved candidate.
    if ((Test-Path -LiteralPath "asset/EnemyCharater/$name.png") -or (Test-Path "$output/${name}_*.png")) {
        Write-Host "Skipping $name; check existing images before requesting another candidate."
        continue
    }
    $rank = if ($name -eq 'Eternity') { 'Final boss complexity. A monumental, haunting and majestic silhouette, a clearly legible clock halo.' } elseif ($name.EndsWith('Elite')) { 'Elite enemy complexity. One bold, menacing silhouette with a distinctive prop.' } else { 'Normal enemy complexity, not boss complexity.' }
    $prompt = @"
Image 1 FearWorm: style reference only for anime line and shapes. Image 2 Death: style reference only for pale watercolor and muted brass. Image 3 Armon: style reference only for simplified values at small size. Do not illustrate those characters.
Use the provided images only as style references for this game's enemy portrait look.
Do not copy their identities, silhouettes, exact weapons, or armor.
Create a new enemy standing portrait.
Pale anime sketch with clean thin line art.
Simple watercolor shading with slightly cleaner color blocks.
Very low surface texture density. Use broad clean color masses and large readable shapes.
Use flat anime color blocking with only soft simple shadow bands.
Avoid dense cracks, scale-like panels, vein-like lines, muscle-fiber strokes, sinew texture, tiny shard patterns, noisy armor seams, faceted polygon brushwork, and over-fragmented surface details.
Complexity should come from the outer silhouette and a few major forms, not from many small internal texture lines or painterly surface strokes.
Perfectly flat solid #00ff00 chroma-key background for local background removal.
The background must be one uniform green color with no shadow, gradient, texture, floor plane, or lighting variation.
Do not use #00ff00 or green rim light anywhere in the enemy itself.
Raw game enemy portrait only, not a finished card template.
No text, no watermark, no logo, no UI frame, no card border.
$rank
Use a simple readable silhouette with only a few large shapes.
Low detail density, low ornament density, fewer internal lines.
No ornate armor, no layered bone armor, no many spikes, no many cloth strips.
Avoid heroic or cinematic presentation.
Keep an uncanny monster silhouette.
Use 1 or 2 strong weird shape motifs such as tendrils, floating body, insect-like curve, blade-like limbs, or asymmetric spikes.
The weirdness should come from the outer silhouette, not dense internal decoration.
Do not make it a plain hooded human or a simple robe figure.
SUBJECT of the new sprite: $($subjects[$name])
Draw ONLY this ONE isolated new enemy, a finished 2D JRPG battle sprite on an absolutely solid pure RGB(0,255,0) greenscreen. Cohesive faction palette: midnight indigo, pale bone ivory, muted antique gold and tiny luminous ice blue accents. Floating in combat facing LEFT. Whole body with all extremities visible inside the square with a clear green margin of 6 percent on every side. Fill most of frame. No cast shadow, no environment, no ground, no platform, no floating particles.
"@
    $job = @{
        Model = 'gpt-image-2.5'
        ReferenceImage = $refs
        Prompt = $prompt
        Quality = 'high'
        Size = '1024x1024'
        OutputName = $name
        OutputPath = $dest
        OutputDir = $output
        RequestTimeoutSec = 600
    }
    & "$PSScriptRoot/openai_image_generate.ps1" @job -DryRun:(-not $Submit)
}
