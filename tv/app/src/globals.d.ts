/** The launcher's version, injected at build time. It must equal the service's. */
declare const __APP_VERSION__: string;

/** The parts of the Tizen web API the launcher uses. Only defined on a TV. */
interface TizenApplicationControlData {
  key: string;
  value: string[];
}
interface TizenApi {
  application: {
    getCurrentApplication(): { appInfo: { packageId: string }; exit(): void };
    launchAppControl(
      control: unknown,
      appId: string,
      onSuccess: () => void,
      onError: (error: { name?: string } | null) => void,
      onReply: { onsuccess: (items: TizenApplicationControlData[] | null) => void; onfailure: () => void },
    ): void;
  };
  ApplicationControl: new (operation: string, uri: null, mime: null, category: null, data: TizenApplicationControlData[]) => unknown;
  ApplicationControlData: new (key: string, value: string[]) => TizenApplicationControlData;
  tvinputdevice?: { registerKey(name: string): void };
}
declare const tizen: TizenApi | undefined;
