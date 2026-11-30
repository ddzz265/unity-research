"""Read a real Vernier GDX-RB over USB, retain raw force CSV, forward to Unity."""
import sys
sys.dont_write_bytecode = True
from pathlib import Path
sys.path.insert(0, 'D:/Codexput/VernierBreathingRuntime/packages')
import argparse
import csv
from datetime import datetime, timezone
import math
import queue
import select
import threading
import time
from breath_bridge import Bridge


def connect(serial=None):
    from godirect import GoDirect
    api = GoDirect(use_ble=False, use_usb=True)
    opened = []
    try:
        for device in api.list_devices():
            if not device.open():
                continue
            opened.append(device)
        belts = [d for d in opened if d.order_code == 'GDX-RB'
                 and (not serial or d.serial_number == serial)]
        if len(belts) != 1:
            found = ', '.join(f'{d.order_code} {d.serial_number}' for d in opened) or 'none'
            raise RuntimeError(f'Expected one USB GDX-RB (use --serial for multiple belts). Found: {found}')
        belt = belts[0]
        for other in opened:
            if other is not belt:
                other.close()
        opened = [belt]
        sensors = belt.list_sensors()
        if not sensors or 1 not in sensors or sensors[1].sensor_units.strip() != 'N':
            raise RuntimeError('GDX-RB Force channel 1 in N was not found.')
        for sensor in sensors.values():
            sensor.enabled = False
        belt.enable_sensors([1])
        if not belt.start(period=50):
            raise RuntimeError('GDX-RB rejected the requested 50 ms sample period.')
        return api, belt, belt.get_enabled_sensors()[0]
    except BaseException:
        for device in opened:
            device.close()
        api.quit()
        raise


class VernierBridge(Bridge):
    def __init__(self, target, output, serial=None):
        self.api = self.belt = None
        self.stop_event = threading.Event()
        self.pending = queue.Queue(maxsize=4096)
        self.failure = None
        self.overflow = 0
        self.worker = None
        super().__init__(target, input_port=0, output=output, source="vernier_gdx_rb_usb")
        try:
            self.api, self.belt, self.sensor = connect(serial)
            self.raw_path = Path(output) / (self.bridge_id + '_vernier_raw.csv')
            self.raw = self.raw_path.open('x', encoding='utf-8-sig', newline='')
            self.write_log({'kind': 'vernier_connected', 'order_code': self.belt.order_code,
                            'serial': self.belt.serial_number, 'period_ms_requested': 50,
                            'channel': 1, 'unit': 'N', 'raw_csv': str(self.raw_path)})
        except BaseException:
            self.close()
            raise

    def acquire(self):
        writer = csv.writer(self.raw)
        writer.writerow(['sample_index', 'nominal_sample_seconds', 'pc_receive_seconds',
                         'utc_receive', 'force_N', 'batch_index', 'batch_size'])
        index = 0
        last_data = last_flush = time.perf_counter()
        try:
            while not self.stop_event.is_set():
                self.belt.read(timeout=1000)
                received = time.perf_counter()
                values = list(self.sensor.values)
                self.sensor.clear()
                if values:
                    last_data = received
                for batch_index, value in enumerate(values):
                    if not math.isfinite(value):
                        raise RuntimeError('Non-finite Force value received from GDX-RB.')
                    writer.writerow([index, index * .05, repr(received),
                                     datetime.now(timezone.utc).isoformat(), repr(value),
                                     batch_index, len(values)])
                    index += 1
                    # The SDK exposes values, not validated hardware timestamps.
                    try:
                        self.pending.put_nowait((value, received))
                    except queue.Full:
                        self.overflow += 1
                if received - last_flush >= 1:
                    self.raw.flush()
                    last_flush = received
                if received - last_data > 5:
                    raise RuntimeError('No USB Force data for 5 seconds. Check belt/cable and restart acquisition.')
        except Exception as exc:
            self.failure = str(exc)
        finally:
            self.raw.flush()

    def run(self):
        print('USB GDX-RB:', self.belt.serial_number, flush=True)
        print('RAW CSV:', self.raw_path, flush=True)
        print('Unity target:', self.target, 'Press Ctrl+C after the experiment.', flush=True)
        self.worker = threading.Thread(target=self.acquire, name='Vernier USB', daemon=True)
        self.worker.start()
        last_flush = time.perf_counter()
        while not self.stop_event.is_set():
            now = time.perf_counter()
            self.service_network(now)
            readable, _, _ = select.select([self.network], [], [], .02)
            if readable:
                self.receive_network()
            while True:
                try:
                    value, received = self.pending.get_nowait()
                except queue.Empty:
                    break
                self.forward_sample(value, 'N', None, received, 'pc_receive', received)
            if self.failure:
                raise RuntimeError(self.failure)
            if now - last_flush >= 1:
                self.log.flush()
                last_flush = now

    def close(self):
        self.stop_event.set()
        if self.worker:
            self.worker.join(2)
        while True:
            try:
                value, received = self.pending.get_nowait()
            except queue.Empty:
                break
            self.forward_sample(value, 'N', None, received, 'pc_receive', received)
        if self.belt:
            try:
                self.belt.stop()
            finally:
                self.belt.close()
        if self.api:
            self.api.quit()
        if getattr(self, 'raw', None):
            self.raw.close()
        if self.log:
            self.write_log({'kind': 'vernier_stop', 'error': self.failure,
                            'forward_queue_dropped': self.overflow})
        super().close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--target', default='127.0.0.1', help='Unity PC or standalone headset IPv4')
    parser.add_argument('--serial')
    parser.add_argument('--output', default='D:/Codexput/SereneNightResponses/Vernier')
    args = parser.parse_args()
    bridge = None
    try:
        bridge = VernierBridge(args.target, args.output, args.serial)
        bridge.run()
    except KeyboardInterrupt:
        pass
    except Exception as exc:
        print('ACQUISITION ERROR:', exc, file=sys.stderr, flush=True)
        return 1
    finally:
        if bridge:
            bridge.close()
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
