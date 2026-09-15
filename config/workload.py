import psutil
import numpy as np
import subprocess
import os
import logging

logger = logging.getLogger(__name__)

def is_cpu_overloaded(interval):
    if psutil.cpu_percent(interval=interval) > 80:
        return True
    else:
        return False
    
def get_number_of_environments_for_workload(factor=0.65):
    number_cpu_instances = int(psutil.cpu_count(logical=True)*((100 - psutil.cpu_percent(interval=5))/100)*factor)
    number_memory_instances = int((psutil.virtual_memory().available/(1024.0 ** 2))/280)-2

    print("Run {} instances in parallel (max possible instances --> cpu: {}, memory: {}).".format(min(number_cpu_instances, number_memory_instances), number_cpu_instances, number_memory_instances))

    return min(number_cpu_instances, number_memory_instances)

def log_process_tree_memory(proc: subprocess.Popen, label: str) -> None:
    try:
        root = psutil.Process(proc.pid)
        processes = [root, *root.children(recursive=True)]
    except psutil.Error:
        return

    rss = 0
    private = 0
    handles = 0

    for child in processes:
        try:
            memory = child.memory_info()
            rss += memory.rss

            if hasattr(memory, "private"):
                private += memory.private

            if os.name == "nt":
                handles += child.num_handles()
        except (psutil.NoSuchProcess, psutil.AccessDenied):
            continue

    virtual_memory = psutil.virtual_memory()
    swap = psutil.swap_memory()

    logging.info(
        "[MEMORY] %s | processes=%d | "
        "tree_rss=%.2f GB | tree_private=%.2f GB | "
        "system_used=%.2f GB | system_available=%.2f GB | "
        "swap_used=%.2f GB | handles=%d",
        label,
        len(processes),
        rss / 1024**3,
        private / 1024**3,
        virtual_memory.used / 1024**3,
        virtual_memory.available / 1024**3,
        swap.used / 1024**3,
        handles,
    )