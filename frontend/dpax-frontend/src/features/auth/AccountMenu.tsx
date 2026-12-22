import { useTheme } from "@/components/theme-provider"
import { useRef, useState } from "react"
import { Menu } from "@base-ui/react/menu"
import { Dialog } from "@base-ui/react/dialog"
import { LogOut, SunMoon, Check, ChevronLeft, UserRound, X } from "lucide-react"
import type { SessionUser } from "./identityApi"

type AccountMenuProps = {
  user: SessionUser
  signingOut: boolean
  onSignOut: () => void
}

const row =
  "flex cursor-pointer items-center gap-3 px-3 py-2.5 outline-none data-highlighted:bg-muted data-disabled:opacity-50"

export function AccountMenu({ user, signingOut, onSignOut }: AccountMenuProps) {
  const { theme, setTheme } = useTheme()
  const [profileOpen, setProfileOpen] = useState(false)
  const trigger = useRef<HTMLButtonElement>(null)
  const account = user.userName || user.email || ""
  const initials = account
    .split("@")[0]
    .split(/[._\s-]+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part[0])
    .join("")
    .toUpperCase()
  const avatar = (
    <span
      className="grid size-9 shrink-0 place-items-center rounded-full bg-primary font-sans text-sm font-semibold text-primary-foreground"
      aria-hidden="true"
    >
      {initials || <UserRound size={18} />}
    </span>
  )
  return (
    <>
      <Menu.Root>
        <Menu.Trigger
          ref={trigger}
          className="p-1"
          aria-label="Account menu"
          disabled={signingOut}
        >
          {signingOut ? "Signing out…" : avatar}
        </Menu.Trigger>
        <Menu.Portal>
          <Menu.Positioner sideOffset={8} align="end" className="z-40">
            <Menu.Popup className="w-56 border bg-card p-1 font-mono text-sm text-card-foreground shadow-lg outline-none">
              <Menu.Item className={row} onClick={() => setProfileOpen(true)}>
                <UserRound size={16} />
                Profile
              </Menu.Item>
              <Menu.SubmenuRoot>
                <Menu.SubmenuTrigger className={row}>
                  <SunMoon size={16} />
                  Theme
                  <ChevronLeft
                    className="ml-auto"
                    size={14}
                    aria-hidden="true"
                  />
                </Menu.SubmenuTrigger>
                <Menu.Portal>
                  <Menu.Positioner
                    className="z-50"
                    side="left"
                    sideOffset={4}
                    collisionAvoidance={{ side: "shift", align: "shift" }}
                  >
                    <Menu.Popup className="w-36 border bg-card p-1 font-mono text-sm text-card-foreground shadow-lg outline-none">
                      <Menu.RadioGroup value={theme} onValueChange={setTheme}>
                        {(["light", "dark", "system"] as const).map((value) => (
                          <Menu.RadioItem
                            className={row}
                            key={value}
                            value={value}
                          >
                            <span className="capitalize">{value}</span>
                            <Menu.RadioItemIndicator className="ml-auto">
                              <Check size={14} />
                            </Menu.RadioItemIndicator>
                          </Menu.RadioItem>
                        ))}
                      </Menu.RadioGroup>
                    </Menu.Popup>
                  </Menu.Positioner>
                </Menu.Portal>
              </Menu.SubmenuRoot>
              <Menu.Separator className="my-1 h-px bg-border" />
              <Menu.Item
                className={row}
                disabled={signingOut}
                onClick={onSignOut}
              >
                <LogOut size={16} />
                Sign out
              </Menu.Item>
            </Menu.Popup>
          </Menu.Positioner>
        </Menu.Portal>
      </Menu.Root>
      <Dialog.Root open={profileOpen} onOpenChange={setProfileOpen}>
        <Dialog.Portal>
          <Dialog.Backdrop className="fixed inset-0 z-40 bg-black/50" />
          <Dialog.Popup
            finalFocus={trigger}
            className="fixed top-1/2 left-1/2 z-50 max-h-[90dvh] w-[min(26rem,92vw)] -translate-x-1/2 -translate-y-1/2 overflow-auto border bg-card p-6 text-card-foreground shadow-xl"
          >
            <div className="flex items-center gap-3 border-b pb-4">
              {avatar}
              <Dialog.Title className="text-xl font-semibold">
                Profile
              </Dialog.Title>
              <Dialog.Close
                aria-label="Close profile"
                className="ml-auto cursor-pointer p-2 hover:bg-muted"
              >
                <X size={18} />
              </Dialog.Close>
            </div>
            <dl className="mt-4 grid gap-4 text-sm">
              {[
                ["Username", user.userName],
                ["Email", user.email],
                ["Role", user.isAdmin ? "Administrator" : "User"],
                ["User ID", user.id],
              ].map(([label, value]) => (
                <div key={label}>
                  <dt className="mb-1 text-xs text-muted-foreground">
                    {label}
                  </dt>
                  <dd className="font-mono wrap-anywhere">{value || "—"}</dd>
                </div>
              ))}
            </dl>
          </Dialog.Popup>
        </Dialog.Portal>
      </Dialog.Root>
    </>
  )
}
