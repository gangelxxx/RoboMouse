"""Prepare a private copy of the pinned Microsoft SysVAD sample for compilation."""
import re
import shutil
import sys
from pathlib import Path

source, target = map(Path, sys.argv[1:])
shutil.copytree(source, target, dirs_exist_ok=True)


def edit(file, *changes):
    path = target / file
    data = path.read_text(encoding="utf-8-sig")
    for pattern, replacement in changes:
        data, matches = re.subn(pattern, replacement, data)
        if matches != 1:
            raise ValueError(f"{path}: expected one match for {pattern}, got {matches}")
    path.write_text(data, encoding="utf-8")


edit("adapter.cpp", (r"    ntStatus = InstallAllRenderFilters\(DeviceObject, Irp, pAdapterCommon\);\s+IF_FAILED_JUMP\(ntStatus, Exit\);", ""))
edit("TabletAudioSample/minipairs.h",
     ("WaveMicIn\"", "WaveRoboMouse\""),
     (r"    &MicArray1Miniports,[\s\S]*?&MicArray3Miniports,", ""))
edit("TabletAudioSample/micinwavtable.h",
     ("MICIN_MIN_SAMPLE_RATE +8000", "MICIN_MIN_SAMPLE_RATE 48000"),
     ("MICIN_MAX_INPUT_STREAMS +5", "MICIN_MAX_INPUT_STREAMS 1"),
     (r"    \{ // 0[\s\S]*?    \{ // 7", "    {"),
     (r"MicInPinSupportedDeviceFormats\[2\].DataFormat, // 16KHz[\s\S]*?MicInPinSupportedDeviceFormats\[2\].DataFormat, // 16KHz",
      "MicInPinSupportedDeviceFormats[0].DataFormat,"),
     (r"static\s+PCPROPERTY_ITEM PropertiesMicInWaveFilter\[\] =\s*\{",
      '#include "Microphone.h"\nstatic PCPROPERTY_ITEM PropertiesMicInWaveFilter[] =\n{\n'
      '    { &RoboMousePcm, 1, KSPROPERTY_TYPE_SET, PropertyHandler_WaveFilter },'))
edit("EndpointsCommon/minwavert.h",
     ("class CMiniportWaveRT :", '#include "Microphone.h"\nclass CMiniportWaveRT :'),
     ("    DECLARE_PROPERTYHANDLER\\(Get_SoundDetectorSupportedPatterns\\);",
      "    Microphone microphone;\n    DECLARE_PROPERTYHANDLER(Get_SoundDetectorSupportedPatterns);"))
edit("EndpointsCommon/minwavert.cpp",
     (r"(PropertyHandler_WaveFilter\s*\([\s\S]*?)    pWaveHelper->AddRef\(\);",
      r"""\1    if (IsEqualGUIDAligned(*PropertyRequest->PropertyItem->Set, RoboMousePcm))
        return pWaveHelper->microphone.Write(PropertyRequest);

    pWaveHelper->AddRef();"""))
edit("EndpointsCommon/minwavertstream.cpp",
     ("case KSSTATE_RUN:", "case KSSTATE_RUN:\n            m_pMiniport->microphone.Reset();"),
     (r"m_ToneGenerator.GenerateSine\(", "m_pMiniport->microphone.Read("))
edit("adapter.cpp", ("!g_DisableUsbSideband", "FALSE"))
edit("common.cpp", (r"#include [<\x22]sysvad.h[>\x22]", "#include <sysvad.h>\n#include <wdmguid.h>"))
# Let Windows implement volume, mute and peak metering in software. SysVAD's
# simulated hardware controls do not actually change the PCM stream.
edit("TabletAudioSample/micintoptable.h",
     (r"    //  FromNode,[\s\S]*?KSPIN_TOPO_BRIDGE \}",
      "    { PCFILTER_NODE, KSPIN_TOPO_MIC_ELEMENTS, PCFILTER_NODE, KSPIN_TOPO_BRIDGE }"),
     (r"SIZEOF_ARRAY\(MicInTopologyNodes\),[^\n]*\n  MicInTopologyNodes,", "0,\n  NULL,"))
edit("EndpointsCommon/minwavertstream.cpp",
     (r"    if \(m_bCapture\)\s*\{\s*ReadRegistrySettings\(\);[\s\S]*?else if \(!g_DoNotCreateDataFiles\)",
      "    if (!m_bCapture && !g_DoNotCreateDataFiles)"))
