package com.toio.ble;

import android.bluetooth.BluetoothDevice;
import android.bluetooth.le.BluetoothLeScanner;
import android.bluetooth.le.ScanFilter;
import android.bluetooth.le.ScanRecord;
import android.bluetooth.le.ScanResult;
import android.bluetooth.le.ScanSettings;
import android.content.Context;
import android.os.ParcelUuid;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;

import android.bluetooth.le.ScanCallback;
import android.util.Log;

public class BleScannerObj extends ScanCallback{
    private BluetoothLeScanner bleScanner;
    private Context context;

    private HashMap<String,BluetoothDevice> bleDevices = new HashMap<String,BluetoothDevice>();
    private HashMap<String,Integer> bleRssi = new HashMap<String,Integer>();
    private final HashMap<String,String> advertisedNames = new HashMap<>();

    private HashMap<String,BluetoothDevice> pubBleDevices = new HashMap<String,BluetoothDevice>();
    private HashMap<String,Integer> pubBleRssi = new HashMap<String,Integer>();
    private HashMap<String,BluetoothDevice> foundDevicesInScan = new HashMap<String,BluetoothDevice>();

    private List<String> pubAddresses = new ArrayList<String>();
    private List<ScanFilter> scanFilters = new ArrayList<>(8);
    private boolean isScanning = false;



    public BleScannerObj(BluetoothLeScanner scanner,Context cxt){
        this.context = cxt;
        this.bleScanner = scanner;
    }

    public void blit(){
        this.pubAddresses.clear();
        this.pubBleDevices.clear();
        this.pubBleRssi.clear();
        synchronized (this) {
            // Unity replaces its entire Android device list on every frame. Keep
            // all addresses seen in this scan, even between advertisements.
            for (Map.Entry<String, BluetoothDevice> entry : bleDevices.entrySet()) {
                String addr = entry.getKey();
                this.pubAddresses.add(addr);
                this.pubBleDevices.put(addr, entry.getValue());
                this.pubBleRssi.put(addr, bleRssi.get(addr));
                this.foundDevicesInScan.put(addr,entry.getValue());
            }
        }
    }

    public int getDeviceNum(){
        return pubAddresses.size();
    }
    public String getDeviceAddr(int idx){
        if(idx < 0 || idx >= pubAddresses.size() ){
            return null;
        }
        return pubAddresses.get(idx);
    }
    public synchronized String getDeviceNameByAddr(String addr){
        // The toio ID is in the advertisement. Android's cached name can be missing.
        String name = advertisedNames.get(addr);
        if (name != null) return name;
        BluetoothDevice d = pubBleDevices.get(addr);
        if(d == null){return null;}
        return d.getName();
    }

    public BluetoothDevice getDeviceByAddr(String addr){
        return pubBleDevices.get(addr);
    }

    public BluetoothDevice getFoundDeviceByAddr(String addr){
        return this.foundDevicesInScan.get(addr);
    }

    public int getRssiByAddr(String addr){
        return pubBleRssi.get(addr);
    }

    public void startScan(String uuid){
        this.clearScanFilter();
        this.addScanFilter(uuid);
        this.startScan();
    }
    public void startScan(){
        if(this.isScanning) {
            return;
        }
        this.foundDevicesInScan.clear();
        synchronized (this) {
            this.bleDevices.clear();
            this.bleRssi.clear();
            this.advertisedNames.clear();
        }

        ScanSettings.Builder scanBuilder = new ScanSettings.Builder();
        ScanSettings settings = scanBuilder.build();
        bleScanner.startScan(this.scanFilters,settings, this );
        this.isScanning = true;
    }
    public void addScanFilter(String uuid){
        UUID uuidObj = UUID.fromString(uuid);
        ScanFilter scanFilter =
                new ScanFilter.Builder().setServiceUuid( new ParcelUuid(uuidObj)).build();
        this.scanFilters.add(scanFilter);
    }
    public void clearScanFilter(){
        scanFilters.clear();
    }

    public void stopScan(){
        bleScanner.stopScan(this);
        // connect() still needs foundDevicesInScan after the scan stops.
        Log.i("BlePlugin", "Scan complete. Unique devices: " + foundDevicesInScan.size());
        synchronized (this) {
            this.bleRssi.clear();
            this.bleDevices.clear();
        }
        this.isScanning = false;
    }

    private synchronized void remember(ScanResult result) {
        BluetoothDevice device = result.getDevice();
        String addr = device.getAddress();
        ScanRecord record = result.getScanRecord();
        if (record != null && record.getDeviceName() != null)
            advertisedNames.put(addr, record.getDeviceName());
        bleDevices.put(addr, device);
        bleRssi.put(addr, result.getRssi());
    }

    public void onScanResult(int callbackType, ScanResult result) {
        super.onScanResult(callbackType,result);
        remember(result);
    }

    @Override
    public void onBatchScanResults(List<ScanResult> results) {
        super.onBatchScanResults(results);
        if(results == null){
            return;
        }
        for (ScanResult result : results) remember(result);
    }

    @Override
    public void onScanFailed(int errorCode) {
        super.onScanFailed(errorCode);
        Log.e("BlePlugin", "Scan failed with code " + errorCode);
    }

}
