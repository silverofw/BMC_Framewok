# Background removal

Serve nobg_tool.html and implement its list and save endpoints in the consumer project.
Set window.BMC_NOBG_CONFIG.apiPrefix before the inline script to mount it at a different route.
WorkerClient takes a Python executable, local Hugging Face model cache and a Python edge-rule
file that exposes halo and bg_remnant. The worker requires Pillow, NumPy, OpenCV, Torch
and Transformers. Models must be available in the local cache. The consumer validates
source paths and controls which files and approval records can be modified.
