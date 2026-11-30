# Lighthouse Keeper (VR)

## Documentation
- [State of the art - Homework 4](https://docs.google.com/document/d/1EIpNnr4yg7cyYmR681d2eWMJL6vHJYoU/edit?usp=sharing&ouid=112303915405704568626&rtpof=true&sd=true)

- [Main Modules - Homework 5](https://docs.google.com/document/d/12SGNewXyobNGTXdxlC5tE6bC3SOVWns8PJDPm7ZQel4/edit?usp=sharing)

## Week 5 unity scene additions
- setup base project with xr
- added an island (from https://sandherostudio.itch.io/low-poly-island)
- generated lighthouse using AI (python blender script)
- added the following assets from internet:
  - table light - https://poly.pizza/m/uJDWrSJGVH
  - desk - https://poly.pizza/m/YJyJam67hJ
  - lantern - https://poly.pizza/m/h1HBWwsIGk
  - motorised spotlight - https://poly.pizza/m/BLq0yBWHce
  - clipboard - https://poly.pizza/m/8H5SDxwMnEA
  - radio - https://poly.pizza/m/ShNRjTDU3i
  - generator - https://poly.pizza/m/K58RQ63qR5
  - power box - https://poly.pizza/m/WFVjj4vnGg
  - binoculars - https://poly.pizza/m/PLmfHOiB08
  - compass - https://poly.pizza/m/LlnxQPETHh
  - marker buoy - https://3dassets.dev/assets/lighthouse-and-rocky-coast-marker-buoy-197873b5
  - foghorn - https://3dassets.dev/assets/lighthouse-and-rocky-coast-foghorn-on-mounting-4abd54cd
  - barometer - https://3dassets.dev/assets/abandoned-weather-station-and-storm-shelter-aneroid-ba-b151829e
  - thermometer - https://3dassets.dev/assets/abandoned-weather-station-and-storm-shelter-maximum-mi-373297fd
  - fuel jerrycan - https://polyfork.dev/asset/fuel-jerrycan-6f1d85

all of these were put on the main scene for graybox testing purposes.

## Week 6 additions

video: https://www.youtube.com/watch?v=zrrIB1fh8L4

- objects grayboxing was mostly done last week
- added skybox
- added ocean shader
- added rain particles
- remade some of the models (can be found in assets -> blender for the .blend files, or assets -> models -> interactables for the .fbx), mostly ai generated with some manual edits:
  - lantern
  - compass
  - power box
  - lever
  - button
  - radio with a few buttons on it

- added interactions for the models:
  - for the lantern: can grab by the handle and have the rest of it spin around as the player moves
  - for the compass: can be grabbed, always points in a certain configurable direction
  - for the power box: can grab the panel handle and open/close it
  - for the lever: grabbable handle, can be smoothly moved up/down
  - for the button: smooth button that uses poke
  - for the radio:
    - switch that uses physical hitbox of the controllers to be hit up/down (kind of clunky atleast without a vr headset), the controllers have sphere colliders that are set on a specific layer to interact with the switch
    - button that can be smoothly poked (same as the button mentioned before)
    - knob switch that can be grabbed and set on 7 levels based on controller rotation

## Week 7-8 additions

- video link: https://www.youtube.com/watch?v=PXwK-9yS-yM

- visual scene additions:
  - new ocean (for the sake of allowing stuff to float) (https://assetstore.unity.com/packages/vfx/shaders/shoreline-stylized-water-for-urp-mobile-desktop-432064)
  - modified fog and lighting (they're volumetric now) (https://github.com/CristianQiu/Unity-URP-Volumetric-Light)

- modified interactables:
  - added new key switch interactable on the new main operations console
  - modified door hinges constraints to break less often (had no idea velocity limits had been a thing)
  - added events for all interactables (so they're actually usable and not just for show now)

- # added BOAT:
  - # very essential. it floats.
  - currently has a predetermined route
  - is able to float at the correct water position
  - is able to tilt nicely along the waves
  - has a nice volumetric light in the back

- added fresnel lens (the big lens in the lighthouse that light up outside):
  - has a nice volumetric cone beam
  - added basic rotations (in different speeds) and on/off function (from the control panel)

- ocean additions:
  - of course the new ocean (slightly less waves for now)
  - added obstacles (currently don't actually do anything):
    - debris, rocks, shipwreck, navigation buoy(also has a nice light)

- lighthouse additions:
  - new lights (bulkhead side lights and 1 ceiling light in the main room)
  - cabinet, control panel, the radio ui, and a few other models to grab

- added a central game script to handle and connect the main lighthouse systems:
  - beacon power and rotation speed
  - interior lights
  - foghorn
  - radio power, frequency, messages and responses

- added functionality to the lighthouse beacon:
  - can be turned on/off using the physical key switch
  - rotation speed can be adjusted using a 7-position knob
  - beacon lights and rotation are controlled by the same script

- added functionality to the interior lights:
  - controlled through the physical lever
  - lights start turned on when the scene starts

- added foghorn functionality:
  - connected the physical button to the foghorn through the game manager
  - pressing the button plays the foghorn audio using an AudioSource

- expanded the radio system:
  - added a radio power switch with an indicator light
  - added a frequency knob with 7 possible positions
  - added a world-space UI for displaying incoming transmissions and response options
  - radio messages are stored in a queue and displayed one at a time
  - messages can be queued even when the radio is turned off, and are displayed once it is powered on
  - added 3 response options for each transmission, which can be selected through the UI
  - added a physical transmit button for submitting the selected response
  - the player must tune to the correct frequency before a response can be submitted
  - added frequency-based text distortion: when tuned incorrectly, random letters in the incoming message and response options are replaced with incorrect characters, the distortion becomes more noticeable the further the frequency is from the required one, and disappears when tuned correctly the actual response options are kept unchanged, so selecting and submitting an answer still uses the original text

- added a basic generator refueling system (for the "repairs" and maintenance part of the project):
  - jerrycan can be grabbed and tilted upside down to pour fuel
  - added a particle system to simulate liquid fuel coming out of the jerrycan
  - fuel is only transferred when the jerrycan's pouring area overlaps the generator's fuel filling area
  - generator tracks the amount of fuel received and has a maximum capacity

- added the base models for future repair updates (made the powerbox door not break as often, added screwdriver and adjustable wrench, the generator and jerrycan)

- fixed the binoculars (now use rendertexture), zoom view uses a RenderTexture displayed through two quads with a zoomed Shader Graph material, seems kind of inconsistent with lighting but it is what it is

- added many models required by everything mentioned before (ai generated with slight manual modifications in blender): generator, jerrycan, workstation_table, boat, fresnel_lens, key_switch, cabinet, control_panel, fishing_boat, navigation_buoy, rocks_cluster, shipwreck, debris, bulkhead_light, ceiling_light, foghorn, screwdriver, wrench

## Week 9 additions

- video link: https://www.youtube.com/watch?v=XzG0uVBkDc0

- restructured most of the directories of the project for slightly better organization and maintainability

- added new interactables: can now use a wrench on bolts, there's a new physical pull cord for the generator, and a cleaning cloth for the fresnel lens

- added a pull cord event system, with events for grabbing, releasing, starting a pull, reaching the pull threshold and returning to rest, the cord also has a dynamic line renderer that follows the handle

- connected the generator to the gameplay loop: interior lights, the lighthouse lens and other equipment consume power (each individually, so they can be independently turned off to save fuel)

- generator fuel consumption is now calculated dynamically based on the sum of all currently active consumers, with individual consumption rates configurable in the inspector

- generator now has 4 states: off, running, out of fuel and faulted; added configurable starting fuel, fuel capacity and starting generator state

- generator can run out of fuel and needs to be refueled using the jerrycan, followed by pulling its starter cord to power it back on

- when the generator runs out of fuel, the interior lights and fresnel lens switch off, but retain their previous switch states and they automatically return to their previous states once the generator is running again

- added low-fuel monitoring (below 25%) and new events for tracking generator state, fuel level and low-fuel status (they aren't in use yet)

- added a generic, reusable led-like text display using textmeshpro, with an amber glow effect, currently integrated into the generator to display its current state

- added fresnel lens maintenance: dirt spots can appear randomly on the 16 flash panels using urp decal projectors, with a dedicated rendering layer to prevent dirt from projecting onto unrelated objects

- the gamemanager can now periodically request fresnel lens maintenance, spawning dirt spots at predefined locations on different panels, dirt spots are reusable and deactivate once cleaned

- added a grabbable cleaning cloth, which requires actual hand movement across the dirt's surface to progressively clean it, cleaning is disabled while the fresnel lens is on

- added a new wrench model and a test bolt with a mounting frame

- implemented a reusable wrench interaction system: the wrench can be grabbed normally, aligned with a bolt, latched onto it and rotated around its axis, to release it user needs pull away from the bolt

- bolt rotation and threaded movement are synchronized with the wrench, allowing the bolt to move forwards or backwards depending on the direction of rotation, thread pitch and maximum travel are made configurable (note: now that i check the video on youtube, the video quality is too poor to tell the bolt is rotating properly, but you have my word)

- boat can now detect collisions with obstacles, and upon impact its movement and water-following systems stop and it begins sinking

- boat also activates a fire particle effect when it starts sinking, and deactivates itself after the sinking sequence finishes (currently set to like 3 seconds)
