"""TFTCoach private local decision worker. One JSON request per line, no network."""
import json
import os
import sys
from pathlib import Path

os.environ.update(HF_HUB_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
                  TOKENIZERS_PARALLELISM="false", OMP_NUM_THREADS="1",
                  OPENBLAS_NUM_THREADS="1", MKL_NUM_THREADS="1")
from edgejev import Agent

directory = Path(__file__).resolve().parent / "model"
agent = Agent(str(directory), threads=2, provider="cpu")
if agent.sess.get_providers() != ["CPUExecutionProvider"]:
    raise RuntimeError("Expected CPU-only model")
for line in sys.stdin:
    try:
        request = json.loads(line)
        result = agent.system_one(request["state"], request["questions"])
        response = json.dumps(result, ensure_ascii=False, allow_nan=False)
    except Exception as exc:
        response = json.dumps({"error": type(exc).__name__})
    print(response, flush=True)
