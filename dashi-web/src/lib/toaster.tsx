import { type Intent, OverlayToaster } from '@blueprintjs/core';
import {
  createContext,
  useCallback,
  useContext,
  useMemo,
  useRef,
  type ReactNode,
} from 'react';

interface ToastApi {
  show: (message: string, intent?: Intent) => void;
}

const ToastContext = createContext<ToastApi>({ show: () => undefined });

/** One toaster for the app, rendered inside the providers (so it is themed). */
export const ToastProvider = ({ children }: { children: ReactNode }) => {
  const toaster = useRef<OverlayToaster | null>(null);
  const show = useCallback((message: string, intent?: Intent) => {
    toaster.current?.show({ message, intent, timeout: 2500 });
  }, []);
  const value = useMemo(() => ({ show }), [show]);
  return (
    <ToastContext.Provider value={value}>
      {children}
      <OverlayToaster ref={toaster} position="bottom" maxToasts={3} />
    </ToastContext.Provider>
  );
};

export const useToast = () => useContext(ToastContext);
